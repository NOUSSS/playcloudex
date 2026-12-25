package com.cloudex.pvp;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.World;
import org.bukkit.entity.Arrow;
import org.bukkit.util.Vector;

// Un piège du Deathrun : une boucle qui ne dépend que du temps de la course. On peut ainsi juger un joueur
// sur ce que son écran lui montrait (Deathrun.tic) et vérifier hors du jeu que le parcours se finit. Repère
// de Bati : h = 0 est le sol, on marche à h = 1, v va vers l'avant.
final class Piege {
    interface Peintre { void en(Image i, int t); }

    interface Effet { void jouer(World w, int ox, int oz); }

    // Ce qu'un piège montre à un moment de sa boucle : ses blocs par-dessus la carte, et où l'on meurt.
    static final class Image {
        final Bati r;
        final Map<Long, B> blocs = new HashMap<>();
        final List<double[]> morts = new ArrayList<>();   // x0, y0, z0, x1, y1, z1
        final Map<List<Object>, Effet> effets = new java.util.LinkedHashMap<>();   // joués une fois, quand l'image arrive ; par contenu (Piege.en)

        Image(Bati r) { this.r = r; }

        Image bloc(int u, int h, int v, B b) { blocs.put(cle(r.wx(u, v), r.y + h, r.wz(u, v)), b); return this; }

        Image boite(int u0, int h0, int v0, int u1, int h1, int v1, B b) { for (int u = u0; u <= u1; u++) for (int h = h0; h <= h1; h++) for (int v = v0; v <= v1; v++) bloc(u, h, v, b); return this; }

        // Mortel sur ces colonnes de blocs, de « bas » à « haut ». marge : de combien on peut mordre sans mourir.
        Image mort(int u0, int v0, int u1, int v1, double bas, double haut, double marge) {
            int xa = r.wx(u0, v0), xb = r.wx(u1, v1), za = r.wz(u0, v0), zb = r.wz(u1, v1);
            morts.add(new double[] { Math.min(xa, xb) + marge, r.y + bas, Math.min(za, zb) + marge, Math.max(xa, xb) + 1 - marge, r.y + haut, Math.max(za, zb) + 1 - marge });
            return this;
        }

        // Des blocs qui tuent dès qu'on les touche, même en s'appuyant dessus : ils arrêteraient sinon celui qui fonce, sans mal.
        Image masse(int u0, int h0, int v0, int u1, int h1, int v1, B b) { return boite(u0, h0, v0, u1, h1, v1, b).mort(u0, v0, u1, v1, h0 + .05, h1 + .95, -.03); }

        Image son(int u, int h, int v, Sound s, float volume, float hauteur) {
            double x = r.wx(u, v) + .5, y = r.y + h + .5, z = r.wz(u, v) + .5;
            effets.put(List.of(s, x, y, z, volume, hauteur), (w, ox, oz) -> w.playSound(new Location(w, ox + x, y, oz + z), s, volume, hauteur));
            return this;
        }

        Image particules(double u, double h, double v, org.bukkit.Effect e, int combien, double etendue, double vitesse) {
            double x = r.x + u * r.ux + v * r.vx + .5, y = r.y + h, z = r.z + u * r.uz + v * r.vz + .5;
            effets.put(List.of(e, x, y, z, combien, etendue, vitesse), (w, ox, oz) -> w.spigot().playEffect(new Location(w, ox + x, y, oz + z), e, 0, 0, (float) etendue, (float) etendue, (float) etendue, (float) vitesse, combien, 40));
            return this;
        }

        // Une vraie flèche, pour l'œil : ce qui tue est la case mortelle qui l'accompagne.
        Image fleche(double u, double h, double v, int sens, double vitesse) {
            double x = r.x + u * r.ux + v * r.vx + .5, y = r.y + h, z = r.z + u * r.uz + v * r.vz + .5;
            effets.put(List.of(Arrow.class, x, y, z, sens, vitesse), (w, ox, oz) -> {
                Arrow a = w.spawnArrow(new Location(w, ox + x, y, oz + z), new Vector(sens * r.ux, .04, sens * r.uz), (float) vitesse, 0);
                a.setFireTicks(200);
                org.bukkit.Bukkit.getScheduler().runTaskLater(org.bukkit.plugin.java.JavaPlugin.getPlugin(Pvp.class), a::remove, 14);
            });
            return this;
        }

        boolean tue(double x, double y, double z) {
            for (double[] m : morts) if (x + .3 > m[0] && x - .3 < m[3] && z + .3 > m[2] && z - .3 < m[5] && y + 1.8 > m[1] && y < m[4]) return true;
            return false;
        }
    }

    final String nom;        // dit au mort : « Des piques »
    final Bati r;
    final int periode, pas;  // en tics
    private final Peintre peintre;
    private final Image[] images;

    Piege(String nom, Bati r, int periode, int pas, Peintre p) { this.nom = nom; this.r = r; this.periode = periode; this.pas = pas; peintre = p; images = new Image[(periode + pas - 1) / pas]; }

    Image en(int t) {
        int k = Math.floorMod(t, periode) / pas;
        if (images[k] == null) {
            Image i = peindre(k * pas), apres = peindre((k + 1) * pas % periode);
            // Un son ou une fumée d'un tic que les images sautent se joue avec celle d'avant : un avertissement perdu tue sans prévenir.
            for (int s = k * pas + 1; s < Math.min(periode, (k + 1) * pas); s++)
                peindre(s).effets.forEach((cle, e) -> { if (!apres.effets.containsKey(cle)) i.effets.putIfAbsent(cle, e); });
            images[k] = i;
        }
        return images[k];
    }

    private Image peindre(int t) { Image i = new Image(r); peintre.en(i, t); return i; }

    // Une position dans un nombre : assez pour une carte, coordonnées négatives comprises.
    static long cle(int x, int y, int z) { return (long) (x + 4096) << 32 | (long) (z + 4096) << 12 | y; }
    static int x(long k) { return (int) (k >> 32) - 4096; }
    static int z(long k) { return (int) (k >> 12 & 0xFFFFF) - 4096; }
    static int y(long k) { return (int) (k & 0xFFF); }

    // Où en est la boucle décalée de « retard ».
    static int tour(int t, int retard, int periode) { return Math.floorMod(t - retard, periode); }

    static final B VIDE = Chantier.AIR, LAVE = B.de(Material.STATIONARY_LAVA), ACIER = B.de(Material.IRON_BLOCK), BARREAU = B.de(Material.IRON_FENCE);

    interface Profil { int en(int v); }

    // ---------- les pièges ----------

    // Une bande de piques (de v0 à v1 compris) sort du sol : elles pointent, puis montent.
    static void pique(Image i, Profil sol, int u0, int u1, int v0, int v1, int t, B pique) {
        if (t < 26) return;
        boolean monte = t >= 36;
        for (int v = v0; v <= v1; v++) for (int u = u0; u <= u1; u++) {
            int h = sol.en(v);
            if (monte) i.bloc(u, h + 1, v, pique).mort(u, v, u, v, h + 1, h + 2.1, .15);
            else i.bloc(u, h, v, B.de(Material.REDSTONE_BLOCK));
        }
        if (t == 36) i.son((u0 + u1) / 2, sol.en(v0) + 1, v0, Sound.IRONGOLEM_THROW, .7f, 1.6f);
    }

    // Une rangée de lances-flèches : « clic », puis la volée traverse de -large à large.
    static final int VOLEE = 12;
    static void volee(Image i, int large, double h, int v, int sens, int t) {
        if (t == 0) i.son(sens * -large, 1, v, Sound.CLICK, .8f, .7f);
        int k = t - VOLEE;
        double vitesse = 1.7;
        if (k == 0) i.fleche(-sens * (large + .2), h, v, sens, vitesse).son(sens * -large, 1, v, Sound.SHOOT_ARROW, .8f, 1);
        if (k < 1 || (k - 1) * vitesse > large * 2 + 1) return;
        int a = (int) Math.floor((k - 1) * vitesse), b = Math.min(2 * large, (int) Math.ceil(k * vitesse));
        int u0 = sens > 0 ? -large + a : large - b, u1 = sens > 0 ? -large + b : large - a;
        i.mort(u0, v, u1, v, h - .3, h + .25, .3);
    }

    // Une lame au bout d'une chaîne, en travers du chemin. pivot : hauteur de l'axe, longueur : jusqu'au tranchant.
    static void hache(Image i, int v, int pivot, double longueur, double amplitude, double phase, B chaine, B lame) {
        double a = amplitude * Math.sin(phase * 2 * Math.PI), s = Math.sin(a), c = Math.cos(a);
        for (double d = 1; d < longueur - 2; d += .5) i.bloc((int) Math.round(s * d), pivot - (int) Math.round(c * d), v, chaine);
        java.util.Set<Long> cases = new java.util.HashSet<>();
        for (double e = 0; e <= 2; e += .5) for (double q = -.8 - e * .7; q <= .81 + e * .7; q += .4) {
            double d = longueur - 2 + e, u = s * d + c * q, h = c * d - s * q;
            cases.add(cle((int) Math.round(u), pivot - (int) Math.round(h), 0));
        }
        for (long k : cases) i.masse(x(k), y(k), v, x(k), y(k), v, lame);
    }

    // Un bloc qui tombe du plafond : prévient en tremblant, s'écrase, remonte. haut : le bas du bloc levé.
    static final int CHUTE = 24;   // tic où il touche le sol
    static void presse(Image i, int u0, int u1, int v0, int v1, int sol, int haut, int epais, int t, B b, B dessous) {
        int h = t < CHUTE - 10 ? haut : t < CHUTE - 4 ? haut - 1 : t < CHUTE ? Math.max(sol + 1, haut - 1 - (haut - sol - 2) * (t - CHUTE + 5) / 5) : t < CHUTE + 14 ? sol + 1 : Math.min(haut, sol + 1 + (t - CHUTE - 14) / 4);
        i.boite(u0, h + 1, v0, u1, h + epais - 1, v1, b).boite(u0, h, v0, u1, h, v1, dessous);
        i.mort(u0, v0, u1, v1, h + .05, h + epais, .1);
        if (t == CHUTE - 10) i.son((u0 + u1) / 2, sol + 1, (v0 + v1) / 2, Sound.PISTON_RETRACT, .7f, .6f);
        if (t == CHUTE) i.son((u0 + u1) / 2, sol + 1, (v0 + v1) / 2, Sound.ZOMBIE_METAL, .6f, .5f).particules((u0 + u1) / 2.0, sol + 1.2, (v0 + v1) / 2.0, org.bukkit.Effect.LARGE_SMOKE, 14, (u1 - u0) / 3.0, .02);
    }

    // Un sol qui chauffe : orange, rouge, puis de la lave, sauf sur les cases sûres.
    interface Sur { boolean en(int u, int v); }
    static void four(Image i, int u0, int u1, int v0, int v1, int t, int lave, int fin, Sur sur) {
        if (t < lave - 22 || t >= fin) return;
        boolean brule = t >= lave;
        B b = brule ? LAVE : B.de(Material.STAINED_CLAY, t < lave - 11 ? 1 : 14);
        for (int u = u0; u <= u1; u++) for (int v = v0; v <= v1; v++) if (!sur.en(u, v)) i.bloc(u, 0, v, b);
        // Dans la lave, donc sous le niveau du sol : au bord d'une case sûre, on tient.
        if (brule) i.mort(u0, v0, u1, v1, 0, .85, 0);
        if (t == lave - 22) i.son((u0 + u1) / 2, 0, (v0 + v1) / 2, Sound.FIZZ, .8f, .5f);
        if (t == lave) i.son((u0 + u1) / 2, 0, (v0 + v1) / 2, Sound.LAVA_POP, 1, .6f).son((u0 + u1) / 2, 0, (v0 + v1) / 2, Sound.FIRE_IGNITE, 1, .6f);
    }

    // Une chose ronde qui roule vers les joueurs, d'un bloc à la fois ; rayon 1 : un rocher de 3 blocs, 0 : un tronc.
    static void rouler(Image i, Profil sol, int u0, int u1, int v, int rayon, int tourne, B b, B veine) {
        for (int a = -rayon; a <= rayon; a++) for (int h = 0; h <= 2 * rayon; h++) for (int u = u0; u <= u1; u++) {
            boolean coin = rayon > 0 && Math.abs(a) == rayon && (h == 0 || h == 2 * rayon) && (u == u0 || u == u1);
            if (!coin) i.masse(u, sol.en(v) + 1 + h, v + a, u, sol.en(v) + 1 + h, v + a, Math.floorMod(a * 2 + h + u + tourne, 4) == 0 ? veine : b);
        }
    }

    // Une boule de trois blocs, posée sur h, le centre en (u, v).
    static void boule(Image i, int u, int h, int v, int tourne, B b, B veine) {
        for (int a = -1; a <= 1; a++) for (int e = 0; e < 3; e++) for (int o = -1; o <= 1; o++)
            if (Math.abs(a) + Math.abs(e - 1) + Math.abs(o) < 3) i.masse(u + a, h + e, v + o, u + a, h + e, v + o, Math.floorMod(a + 2 * e + o + tourne, 4) == 0 ? veine : b);
    }

    // Un glaçon de deux sur deux au plafond : il craque, tombe, se brise, repousse.
    static void glacon(Image i, int u, int v, int sol, int haut, int t, B b, B pointe) {
        if (t < 16) {
            if (t >= 12 || t % 4 < 2) i.boite(u, haut - 1, v, u + 1, haut, v + 1, b).bloc(u, haut - 2, v, pointe); else i.boite(u, haut - 1, v, u + 1, haut, v + 1, b);
            if (t == 0) i.son(u, sol + 1, v, Sound.GLASS, .7f, 1.7f);
            if (t % 4 == 0) i.particules(u + .5, sol + 1.3, v + .5, org.bukkit.Effect.SNOW_SHOVEL, 6, .4, .02);
        } else if (t < 20) {
            int h = haut - (haut - sol - 1) * (t - 15) / 4;
            i.masse(u, h, v, u + 1, h + 1, v + 1, b);
        } else if (t < 24) {
            i.masse(u, sol + 1, v, u + 1, sol + 1, v + 1, b);
            if (t == 20) i.son(u, sol + 1, v, Sound.GLASS, 1, .6f).particules(u + .5, sol + 1.6, v + .5, org.bukkit.Effect.SNOW_SHOVEL, 24, .7, .1);
        } else if (t >= 40) i.boite(u, haut, v, u + 1, haut, v + 1, b);
    }

    // De l'eau brûlante sort d'un trou de u0 à u1 : elle bouillonne, puis jaillit.
    static void geyser(Image i, int u0, int u1, int v0, int v1, int sol, int t, B eau) {
        double u = (u0 + u1) / 2.0, v = (v0 + v1) / 2.0;
        if (t < 14) { if (t % 4 == 0) i.particules(u, sol + 1.2, v, org.bukkit.Effect.CLOUD, 5, .3, .03); if (t == 0) i.son(u0, sol, v0, Sound.LAVA_POP, 1, .6f); return; }
        if (t >= 38) return;
        int h = t < 18 ? 2 : t < 34 ? 5 : 2;
        i.boite(u0, sol + 1, v0, u1, sol + h, v1, eau).mort(u0, v0, u1, v1, sol + .8, sol + h + .8, .12);
        if (t == 14) i.son(u0, sol, v0, Sound.FIZZ, 1, .7f);
        if (t % 4 == 2) i.particules(u, sol + h + 1, v, org.bukkit.Effect.CLOUD, 8, .5, .06);
    }

    // Une lame ronde qui va et vient dans une fente en travers du chemin.
    static void scie(Image i, int u, int h, int v, int tourne, B lame, B dent) {
        for (int a = -2; a <= 2; a++) for (int e = 0; e < 3; e++) if (Math.abs(a) + e < 4 && !(Math.abs(a) == 2 && e == 2)) i.masse(u + a, h + e, v, u + a, h + e, v, Math.floorMod(a + e + tourne, 2) == 0 && (Math.abs(a) == 2 || e == 2) ? dent : lame);
    }

    // Une grille qui tombe derrière celui qui court, ou devant celui qui traîne.
    static void herse(Image i, int demi, int sol, int v, int haut, int t, B b) {
        int h = t < 10 ? haut : t < 14 ? haut - (haut - 1) * (t - 9) / 4 : t < 36 ? 1 : Math.min(haut, 1 + (t - 36) / 3);
        for (int k = h; k < h + 4; k++) i.boite(-demi, sol + k, v, demi, sol + k, v, b);
        if (t >= 10 && t < 16) i.mort(-demi, v, demi, v, sol + h, sol + h + 3.9, .1);
        if (t == 2) i.son(0, sol + 3, v, Sound.PISTON_RETRACT, .7f, .5f);
        if (t == 14) i.son(0, sol + 1, v, Sound.ANVIL_LAND, .5f, .7f);
    }

    // Une barre au ras du sol qui tourne autour d'un mât : on la saute.
    static void barre(Image i, int u, int h, int v, double r0, double r1, double angle, B b) {
        java.util.Set<Long> cases = new java.util.HashSet<>();
        for (double d = r0; d <= r1; d += .4) cases.add(cle(u + (int) Math.round(Math.cos(angle) * d), 0, v + (int) Math.round(Math.sin(angle) * d)));
        for (long k : cases) i.bloc(x(k), h, z(k), b).mort(x(k), z(k), x(k), z(k), h + .1, h + .9, .12);
    }

    // Des barils de poudre : la mèche clignote, tout saute sur toute la largeur, puis le sol brûle un moment.
    static void poudre(Image i, int demi, int bord, int v, int portee, int sol, int t, B feu) {
        for (int s : new int[] { -bord, bord }) if (t < 26) i.boite(s, sol + 1, v, s, sol + 2, v + 1, t >= 4 && t / (t < 16 ? 4 : 2) % 2 == 0 ? B.de(Material.WOOL) : B.de(Material.TNT));
        if (t == 4) i.son(0, sol + 1, v, Sound.FUSE, 1, 1);
        if (t < 26 || t >= 44) return;
        i.mort(-demi, v - portee, demi, v + 1 + portee, sol + 1, sol + (t < 30 ? 3.5 : 1.7), .15);
        if (t == 26) { i.son(0, sol + 1, v, Sound.EXPLODE, 1.6f, .9f); for (int u = -demi; u <= demi; u += demi) i.particules(u, sol + 1.5, v + .5, org.bukkit.Effect.EXPLOSION_LARGE, 3, .8, 0); }
        if (t >= 28) for (int u = -demi; u <= demi; u++) for (int w = v - portee; w <= v + 1 + portee; w++) i.bloc(u, sol + 1, w, feu);
    }

    // L'eau envahit une zone, sauf ce qui dépasse : on monte sur une caisse et on attend.
    interface Libre { boolean en(int u, int h, int v); }
    static void vague(Image i, int u0, int u1, int v0, int v1, int t, int monte, int descend, Libre libre, B eau) {
        if (t == monte - 24 || t == monte - 14) i.son((u0 + u1) / 2, 2, (v0 + v1) / 2, Sound.NOTE_BASS_GUITAR, 2, .6f);
        if (t < monte - 24 || t >= descend) return;
        if (t < monte) { if (t % 4 == 0) for (int v = v0 + 2; v <= v1; v += 5) i.particules((u0 + u1) / 2.0, 1.1, v, org.bukkit.Effect.SPLASH, 12, 1.4, 0); return; }
        int h = t < monte + 4 || t >= descend - 4 ? 1 : 2;
        for (int u = u0; u <= u1; u++) for (int v = v0; v <= v1; v++) for (int k = 1; k <= h; k++) if (libre.en(u, k, v)) i.bloc(u, k, v, eau);
        i.mort(u0, v0, u1, v1, 1, h + .6, 0);
        if (t == monte) i.son((u0 + u1) / 2, 2, (v0 + v1) / 2, Sound.SPLASH, 2, .5f);
    }

    // Une crémaillère : des dents de deux de large défilent en travers du chemin, on passe dans le creux.
    static final int DENT = 7;
    static void cremaillere(Image i, int demi, int sol, int v, int sens, int t, B b, B bout) {
        int k = t / 4;
        for (int u = -demi; u <= demi; u++) { int q = Math.floorMod(u - sens * k, DENT); if (q < 2) i.masse(u, sol + 1, v, u, sol + 2, v, b).bloc(u, sol + 2, v, bout); }
        if (t % 28 == 0) i.son(0, sol + 1, v, Sound.STEP_LADDER, .8f, .6f);
    }

    // Un rideau de vapeur sort des tuyaux : un sifflement, puis il brûle.
    static void vapeur(Image i, int demi, int sol, int v, int haut, int t, int dure, B b) {
        if (t < 12) { if (t % 4 == 0) for (int u = -demi; u <= demi; u += 2) i.particules(u, sol + 1.2, v, org.bukkit.Effect.CLOUD, 2, .1, .02); if (t == 0) i.son(0, sol + 1, v, Sound.FIZZ, .4f, 1.8f); return; }
        if (t >= 12 + dure) return;
        int h = t < 15 ? 1 : haut;
        i.boite(-demi, sol + 1, v, demi, sol + h, v, b).mort(-demi, v, demi, v, sol + 1, sol + h + .8, .2);
        if (t == 12) i.son(0, sol + 1, v, Sound.FIZZ, 1, .8f);
        if (t % 4 == 0) for (int u = -demi; u <= demi; u += 2) i.particules(u, sol + 1.8, v, org.bukkit.Effect.CLOUD, 4, .4, .05);
    }

    // Un coucou jaillit de son chalet, au mur de gauche, et balaie le chemin jusqu'en u1.
    static void coucou(Image i, int u0, int u1, int sol, int v, int t, B corps, B bec, B oeil) {
        int l = u1 - u0, n = t < 10 ? t < 5 ? 1 : 0 : t < 14 ? l * (t - 9) / 4 : t < 24 ? l : t < 40 ? l - l * (t - 24) / 16 : 0;
        if (t == 10) i.son(u0, sol + 2, v, Sound.NOTE_PIANO, 1.2f, 1.4f);
        if (t == 14) i.son(u0, sol + 2, v, Sound.NOTE_PIANO, 1.2f, 1.1f);
        if (n < 1) return;
        int f = u0 + n;
        for (int u = u0; u < f - 2; u++) i.masse(u, sol + 1, v, u, sol + 1, v + 1, B.de(Material.IRON_BLOCK));
        i.masse(Math.max(u0, f - 2), sol + 1, v, f - 1, sol + 2, v + 1, corps).masse(f, sol + 1, v, f, sol + 1, v + 1, bec);
        if (f - 1 > u0) i.bloc(f - 1, sol + 2, v, oeil).bloc(f - 1, sol + 2, v + 1, oeil);
    }

    // Une roue dentée debout, de deux blocs d'épaisseur (u et u + 1), qui roule sur le chemin ; rayon 2.
    static void roue(Image i, Profil sol, int u, int v, int tourne, B b, B dent) {
        int s = sol.en(v);
        for (int a = -2; a <= 2; a++) for (int e = 0; e < 5; e++) {
            int d = Math.abs(a) + Math.abs(e - 2);
            if (d > 3 || a == 0 && e == 2) continue;
            i.masse(u, s + 1 + e, v + a, u + 1, s + 1 + e, v + a, d == 3 && Math.floorMod(a + e + tourne, 2) == 0 ? dent : b);
        }
    }

    // Le marteau d'un automate posté à gauche en u : levé, il s'abat sur le chemin, puis remonte.
    static void marteau(Image i, int u, int sol, int v, int longueur, int t, B manche, B tete) {
        double a = t < 20 ? 90 + (t < 12 ? 0 : 8) : t < 24 ? 98 - (t - 19) * 24.5 : t < 36 ? 0 : Math.min(90, (t - 36) * 4.5);
        double r = Math.toRadians(a), c = Math.cos(r), s = Math.sin(r);
        int hu = u + (int) Math.round(c * longueur), hh = sol + 2 + (int) Math.round(s * longueur);
        for (double d = 0; d < longueur - 1; d += .5) i.bloc(u + (int) Math.round(c * d), sol + 2 + (int) Math.round(s * d), v, manche);
        if (a > 80) { i.boite(hu - 1, hh - 1, v - 1, hu + 1, hh + 1, v + 1, tete); }
        else i.masse(hu - 1, hh - 1, v - 1, hu + 1, hh + 1, v + 1, tete).mort(u + 1, v, hu, v, sol + 1, hh + 1, .1);
        if (t == 12) i.son(u, sol + 6, v, Sound.PISTON_RETRACT, 1, .5f);
        if (t == 23) i.son(hu, sol + 1, v, Sound.ANVIL_LAND, 1, .5f).particules(hu, sol + 1.2, v, org.bukkit.Effect.LARGE_SMOKE, 14, 1.2, .02);
    }

    // Une masse ronde au bout d'une tige, dans le plan (u, h) : le balancier d'une horloge.
    static void balancier(Image i, int pivot, double longueur, double amplitude, double phase, double rayon, B tige, B poids, B coeur) {
        double a = amplitude * Math.sin(phase * 2 * Math.PI), s = Math.sin(a), c = Math.cos(a);
        for (double d = 1; d < longueur - rayon; d += .5) i.bloc((int) Math.round(s * d), pivot - (int) Math.round(c * d), 0, tige);
        int u = (int) Math.round(s * longueur), h = pivot - (int) Math.round(c * longueur), n = (int) Math.ceil(rayon);
        for (int x = -n; x <= n; x++) for (int y = -n; y <= n; y++) for (int z = -1; z <= 1; z++) {
            double d = Math.hypot(x, y) + Math.abs(z) * .7;
            if (d <= rayon) i.masse(u + x, h + y, z, u + x, h + y, z, d < rayon - 1.4 ? coeur : poids);
        }
    }

    // Une aiguille d'horloge dans le plan du chemin (v, h), large de tout le rebord.
    static void aiguille(Image i, int demi, int pivot, int v, double r0, double r1, double angle, B b) {
        java.util.Set<Long> cases = new java.util.HashSet<>();
        for (double d = r0; d <= r1; d += .4) cases.add(cle(v + (int) Math.round(Math.sin(angle) * d), pivot + (int) Math.round(Math.cos(angle) * d), 0));
        for (long k : cases) if (y(k) > 0) i.masse(-demi, y(k), x(k), demi, y(k), x(k), b);
    }

    // Un contrepoids qui monte et descend sans arrêt au bout de sa chaîne.
    static void poids(Image i, int u0, int u1, int v0, int v1, int sol, int haut, double phase, B b, B chaine) {
        int h = sol + 1 + (int) Math.round((haut - 1) * Math.max(0, Math.min(1, .5 + .75 * Math.cos(phase * 2 * Math.PI))));
        i.masse(u0, h, v0, u1, h + 1, v1, b);
        for (int k = h + 2; k <= sol + haut + 2; k++) i.bloc((u0 + u1) / 2, k, (v0 + v1) / 2, chaine);
    }

    // Une cloche qui se balance en travers du chemin.
    static void cloche(Image i, int v, int pivot, double longueur, double amplitude, double phase, B b, B bord) {
        double a = amplitude * Math.sin(phase * 2 * Math.PI), s = Math.sin(a), c = Math.cos(a);
        for (double d = 1; d < longueur - 5; d += .5) i.bloc((int) Math.round(s * d), pivot - (int) Math.round(c * d), v, B.de(Material.IRON_FENCE));
        Map<Long, B> cases = new HashMap<>();
        for (double e = 0; e <= 5; e += .5) { double l = e < 1 ? .6 : e < 4 ? 1.6 : 2.6; for (double q = -l; q <= l + .01; q += .4) for (int o = -1; o <= 1; o++) { double d = longueur - 5 + e; cases.put(cle((int) Math.round(s * d + c * q), pivot - (int) Math.round(c * d - s * q), v + o + 100), e > 4 ? bord : b); } }
        for (Map.Entry<Long, B> k : cases.entrySet()) i.masse(x(k.getKey()), y(k.getKey()), z(k.getKey()) - 100, x(k.getKey()), y(k.getKey()), z(k.getKey()) - 100, k.getValue());
    }

    // La gueule d'une gargouille, à gauche en u0, crache le feu jusqu'en u1, sur deux de large.
    static void souffle(Image i, int u0, int u1, int sol, int v, int t, int dure) {
        if (t < 14) { if (t % 4 == 0) i.particules(u0, sol + 2.5, v + .5, org.bukkit.Effect.LAVA_POP, 2, .2, 0); if (t == 0) i.son(u0, sol + 2, v, Sound.GHAST_CHARGE, .6f, .7f); return; }
        if (t >= 14 + dure) return;
        int l = Math.min(u1 - u0, (t - 13) * 2);
        i.boite(u0, sol + 1, v, u0 + l, sol + 2, v + 1, B.de(Material.FIRE)).mort(u0, v, u0 + l, v + 1, sol + 1, sol + 2.8, .15);
        if (t == 14) i.son(u0, sol + 2, v, Sound.GHAST_FIREBALL, .7f, .7f);
        if (t % 4 == 0) for (int u = u0; u <= u0 + l; u += 2) i.particules(u, sol + 1.7, v + .5, org.bukkit.Effect.FLAME, 6, .5, .04);
    }

    // La foudre : le toit s'éclaire là où elle va tomber. Muette, car le vrai tonnerre s'entend de tout le monde.
    static void foudre(Image i, int u, int sol, int v, int t, B marque) {
        if (t >= 30) return;
        for (int a = -1; a <= 1; a++) for (int o = -1; o <= 1; o++) if (t < 26 && (t < 14 || t / 2 % 2 == 0)) i.bloc(u + a, sol, v + o, marque);
        if (t == 0) i.son(u, sol + 1, v, Sound.NOTE_PLING, .7f, 1.8f);
        if (t % 6 == 0 && t < 26) i.particules(u, sol + 1.4, v, org.bukkit.Effect.MAGIC_CRIT, 8, .8, .1);
        if (t >= 26) i.mort(u - 1, v - 1, u + 1, v + 1, sol + 1, sol + 9, .1);
        if (t == 26) { double x = i.r.wx(u, v) + .5, y = i.r.y + sol + 1, z = i.r.wz(u, v) + .5; i.effets.put(List.of("foudre", x, y, z), (w, ox, oz) -> { Location l = new Location(w, ox + x, y, oz + z); w.spigot().strikeLightningEffect(l, true); w.playSound(l, Sound.AMBIENCE_THUNDER, 1.5f, 1.2f); }); }
    }

    // Une bête sort de l'eau à gauche, en u0 : deux yeux, puis la gueule claque jusqu'en u1, sur trois de large.
    static void gueule(Image i, int u0, int u1, int sol, int v, int t, B peau, B oeil) {
        if (t < 16) { if (t % 8 < 6) i.bloc(u0, sol, v - 1, oeil).bloc(u0, sol, v + 1, oeil).bloc(u0, sol, v, peau); if (t % 4 == 0) i.particules(u0, sol + 1, v, org.bukkit.Effect.SPLASH, 8, .8, 0); if (t == 0) i.son(u0, sol, v, Sound.WATER, .8f, .7f); return; }
        if (t >= 44) return;
        int sens = u1 > u0 ? 1 : -1, l = Math.abs(u1 - u0), n = t < 20 ? l * (t - 15) / 4 : t < 30 ? l : Math.max(0, l - l * (t - 30) / 14);
        boolean ouverte = t < 20;
        for (int k = 0; k <= n; k++) for (int o = -1; o <= 1; o++) {
            int u = u0 + sens * k;
            i.masse(u, sol + 1, v + o, u, sol + 1, v + o, k > n - 4 && o != 0 && k % 2 == 0 ? B.de(Material.QUARTZ_BLOCK) : peau);
            if (k > n - 5) i.masse(u, sol + (ouverte ? 3 : 2), v + o, u, sol + (ouverte ? 3 : 2), v + o, k == n - 4 && o != 0 ? oeil : peau);
        }
        if (t == 16) i.son(u0, sol + 1, v, Sound.HORSE_ZOMBIE_DEATH, 1, .6f);
        if (t == 20) i.son(u1, sol + 1, v, Sound.IRONGOLEM_HIT, 1, .8f);
    }

    // Des pierres qui vont et viennent : pleines, pâles juste avant de disparaître. q : u0, v0, u1, v1, retard.
    static void pierres(Image i, int[][] q, int h, int periode, int tient, int t, B b, B pale) {
        for (int[] x : q) { int k = tour(t, x[4], periode); if (k < tient) i.boite(x[0], h, x[1], x[2], h, x[3], k >= tient - 18 && k / 4 % 2 == 0 ? pale : b); }
    }

    // Une trappe dans le sol : elle clignote, s'ouvre, se referme.
    static void trappe(Image i, int u0, int v0, int u1, int v1, int h, int t, int ouvre, int dure, B alerte) {
        if (t < ouvre - 18 || t >= ouvre + dure) return;
        if (t >= ouvre) i.boite(u0, h, v0, u1, h, v1, VIDE); else if (t / 3 % 2 == 0) i.boite(u0, h, v0, u1, h, v1, alerte);
        if (t == ouvre - 18) i.son((u0 + u1) / 2, h, (v0 + v1) / 2, Sound.CLICK, .7f, .8f);
        if (t == ouvre) i.son((u0 + u1) / 2, h, (v0 + v1) / 2, Sound.DOOR_OPEN, .9f, .6f);
    }

    // Un boulet en cloche : le point de chute rougit, il tombe là, le sol brûle un instant.
    static void tir(Image i, double u0, double h0, double v0, int u1, int v1, int sol, double haut, int t, int vol, B b) {
        if (t >= vol + 14) return;
        if (t < vol) {
            for (int a = -1; a <= 1; a++) for (int o = -1; o <= 1; o++) if (Math.abs(a) + Math.abs(o) < 2 || t > vol / 2) if (t < vol / 2 || t / 3 % 2 == 0) i.bloc(u1 + a, sol, v1 + o, B.de(Material.STAINED_CLAY, 14));
            double k = t / (double) vol;
            int u = (int) Math.floor(u0 + (u1 - u0) * k), v = (int) Math.floor(v0 + (v1 - v0) * k), h = (int) Math.floor(h0 + (sol + 1 - h0) * k + haut * 4 * k * (1 - k));
            if (h > sol) i.masse(u, h, v, u + 1, h + 1, v + 1, b);
            if (t == 0) i.son((int) u0, (int) h0, (int) v0, Sound.EXPLODE, .6f, 1.5f);
            return;
        }
        i.boite(u1 - 1, sol + 1, v1 - 1, u1 + 1, sol + 1, v1 + 1, B.de(Material.FIRE)).mort(u1 - 1, v1 - 1, u1 + 1, v1 + 1, sol + 1, sol + (t < vol + 4 ? 3 : 1.6), .15);
        if (t == vol) i.son(u1, sol + 1, v1, Sound.EXPLODE, 1, 1).particules(u1, sol + 1.5, v1, org.bukkit.Effect.EXPLOSION_LARGE, 2, .5, 0);
    }

    // Deux murs qui se referment sur le couloir.
    static void etau(Image i, int demi, int v0, int v1, int sol, int haut, int t, B b, B bout) {
        int n = t < 16 ? t > 8 && t / 2 % 2 == 0 ? 1 : 0 : t < 28 ? 1 + (demi * (t - 15) + 11) / 12 : t < 40 ? demi + 1 : Math.max(0, demi + 1 - (t - 40) * (demi + 1) / 20);
        for (int k = 0; k < n; k++) for (int s = -1; s <= 1; s += 2) { int u = s * (demi - k); if (k == demi && s > 0) continue; i.masse(u, sol + 1, v0, u, sol + haut, v1, k == n - 1 ? bout : b); }
        if (t == 8) i.son(0, sol + 1, (v0 + v1) / 2, Sound.PISTON_RETRACT, 1, .5f);
        if (t == 27) i.son(0, sol + 1, (v0 + v1) / 2, Sound.ANVIL_LAND, .7f, .5f);
    }

    // Des pales qui tournent en travers du chemin autour d'un moyeu en (u, pivot).
    static void helice(Image i, int u, int v, int pivot, double r, double angle, int pales, B b, B bout) {
        java.util.Set<Long> cases = new java.util.HashSet<>();
        for (int k = 0; k < pales; k++) for (double d = 0; d <= r; d += .4) for (double q = -.4; q <= .4; q += .8) {
            double a = angle + k * 2 * Math.PI / pales;
            int h = pivot - (int) Math.round(Math.cos(a) * d - Math.sin(a) * q);
            if (h > 0) cases.add(cle(u + (int) Math.round(Math.sin(a) * d + Math.cos(a) * q), h, 0));
        }
        for (long k : cases) i.masse(x(k), y(k), v, x(k), y(k), v, Math.hypot(x(k) - u, y(k) - pivot) > r - 1.3 ? bout : b);
    }

    // Une porte pleine, qu'elle soit fermée ou non : on s'y appuie sans mal, on meurt pris dedans.
    static void battant(Image i, int u0, int u1, int v, int sol, int haut, B b) { i.boite(u0, sol + 1, v, u1, sol + haut, v, b).mort(u0, v, u1, v, sol + 1.1, sol + haut, .2); }

    // Une flambée qui balaie le couloir ; « ep » : son épaisseur, en avant de v.
    static void flambee(Image i, int demi, int v, int ep, int sol, int haut) {
        i.boite(-demi, sol + 1, v, demi, sol + haut, v + ep - 1, B.de(Material.FIRE)).mort(-demi, v, demi, v + ep - 1, sol + 1, sol + haut + .8, .15);
        i.particules(0, sol + 1.6, v, org.bukkit.Effect.FLAME, 8, demi / 2.0, .03);
    }

    // Un rideau tombe du plafond, coule, puis se tarit.
    static void rideau(Image i, int u0, int u1, int v0, int v1, int sol, int haut, int t, int dure, B b) {
        if (t < 14) { i.boite(u0, haut, v0, u1, haut, v1, b); if (t % 4 == 0) i.particules((u0 + u1) / 2.0, haut - .5, (v0 + v1) / 2.0, org.bukkit.Effect.LAVADRIP, 6, (u1 - u0) / 3.0, 0); if (t == 0) i.son((u0 + u1) / 2, haut, v0, Sound.LAVA_POP, 1, .7f); return; }
        if (t >= 18 + dure) return;
        int bas = Math.max(sol + 1, haut - (haut - sol) * (t - 13) / 4), h = t < 14 + dure ? haut : haut - (haut - sol) * (t - 13 - dure) / 4;
        if (h < bas) return;
        i.boite(u0, bas, v0, u1, h, v1, b).mort(u0, v0, u1, v1, bas, h + .9, .12);
        if (t == 18) i.son((u0 + u1) / 2, sol + 1, v0, Sound.FIZZ, .8f, .6f);
    }

    // Un mur plein qui avance, percé d'un seul trou de deux de large, trois de haut, à partir de (u, h).
    static void pan(Image i, int demi, int v, int sol, int haut, int u, int h, B b, B cadre) {
        for (int a = -demi; a <= demi; a++) for (int e = 1; e <= haut; e++) {
            if (a >= u && a <= u + 1 && e >= h && e < h + 3) continue;
            i.masse(a, sol + e, v, a, sol + e, v, a >= u - 1 && a <= u + 2 && e >= h - 1 && e <= h + 3 ? cadre : b);
        }
    }

    // Un convoi qui traverse : de la tête à « tete - longueur », ce qui dépasse de u0 à u1 est caché dans les tunnels.
    static void convoi(Image i, int u0, int u1, int sol, int v0, int v1, int tete, int longueur, int sens, B caisse, B toit, B nez) {
        for (int k = 0; k < longueur; k++) {
            int u = sens > 0 ? tete - k : -(tete - k);
            if (u < u0 || u > u1 || k % 7 == 6) continue;
            i.masse(u, sol + 1, v0, u, sol + 2, v1, k == 0 ? nez : caisse).masse(u, sol + 3, v0, u, sol + 3, v1, toit);
        }
    }
}
