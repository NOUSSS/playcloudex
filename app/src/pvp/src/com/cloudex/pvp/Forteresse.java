package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun, au large des cimes : la forteresse du Jarl. On traverse la banquise, on monte à l'assaut des remparts,
// on en fait le tour, puis on gravit le donjon jusqu'à la salle du trône et la proue du grand drakkar.
final class Forteresse extends Acte {
    static final int MER = 58;
    static final B NOIR = de(Material.LOG_2, 1), CLAIE = de(Material.DARK_OAK_FENCE), ANDESITE = de(Material.STONE, 6), VIVE = de(Material.ICE), CHAUDRON = de(Material.COAL_BLOCK), MURET = de(Material.COBBLE_WALL);
    static final Style FORT = new Style(new B[] { BRIQUE, BRIQUE, ANDESITE, de(Material.SMOOTH_BRICK, 2) }, new B[] { BRIQUE, BRIQUE, de(Material.SMOOTH_BRICK, 2), ANDESITE, PIERRE }, ANDESITE, NOIR, MURET, LUEUR, de(Material.LAPIS_BLOCK), Material.SMOOTH_STAIRS);
    static final Style BANQUISE = new Style(new B[] { NEIGE, NEIGE, GLACE }, new B[] { GLACE, NEIGE, GLACE }, GLACE, NOIR, CLAIE, LUEUR, de(Material.LAPIS_BLOCK), Material.QUARTZ_STAIRS);
    // Les glaçons de la banquise : u, v du coin, largeur, longueur.
    static final int[][] FLOES = { { -1, 6, 3, 3 }, { 1, 11, 3, 3 }, { -2, 15, 3, 4 }, { -3, 22, 3, 3 }, { 0, 26, 3, 3 }, { 1, 31, 4, 3 }, { -2, 35, 3, 3 }, { -1, 41, 3, 4 } };
    // Où tombent les boulets : u, v, retard.
    static final int[][] BOULETS = { { 0, 10, 0 }, { -2, 14, 34 }, { 2, 14, 68 }, { 0, 18, 50 }, { 2, 22, 16 }, { -2, 23, 82 }, { 0, 27, 32 }, { -2, 31, 0 }, { 2, 31, 60 }, { 0, 35, 76 }, { 2, 39, 24 }, { -2, 40, 48 } };
    static final int[] DISQUES = { 10, 24, 38 };
    // Les quatre côtés du donjon où l'escalier passe : x, y, z, sens.
    private final Bati[] cotes;
    static final Profil VOLEE_MARCHES = pente(2, 20, 6);

    Forteresse(Piste p, int dx) {
        super(p, dx);
        fond = MER - 4;
        podium(76, FORT);
        cotes = new Bati[] { r(-11, 77, 11, 0), r(11, 83, 11, 3), r(11, 89, -11, 2) };
        decor(this::terrain);
        decor(this::donjon);
        s = BANQUISE;
        place(-52, 62, -52, 5);
        banquise(r(-52, 62, -52, 0));
        place(0, 62, -52, 5);
        s = FORT;
        for (int[] q : new int[][] { { 52, 70, -52 }, { 52, 70, 0 }, { 52, 74, 52 }, { 0, 74, 52 }, { -52, 74, 52 }, { -52, 74, 0 } }) tourelle(q[0], q[1], q[2]);
        boulets(r(0, 62, -52, 0));
        pontLevis(r(52, 70, -52, 1));
        lances(r(52, 70, 0, 1));
        bras(r(52, 74, 52, 2));
        portes(r(0, 74, 52, 2));
        gardes(r(-52, 74, 52, 3));
        beliers(r(-52, 74, 0, 0));
        escalier(r(-11, 74, 0, 1));
        trone(r(-11, 98, 3, 1));
        proue(r(20, 98, 0, 0));
    }

    // Une place en haut d'une grosse tour ronde, avec ses créneaux.
    private void tourelle(int x, int y, int z) {
        place(x, y, z, 5);
        decor(c -> { for (int h = fond; h < y; h++) { int k = h; double q = h > y - 4 ? 6.4 : 5.4; c.disque(x + dx, h, z, q, (a, b, d) -> d > q - 1.8 ? k == y - 4 ? ANDESITE : k % 9 == 4 && Math.floorMod(a - b, 5) == 0 ? CLAIE : choix(c, FORT.mur(), a, k, b) : null); } });
    }

    private void banquise(Bati r) {
        droite(r, BOUT, PLAT, 0);
        for (int n = 0; n < 6; n++) {
            int[] f = FLOES[n + 1]; int v = f[1], sens = n % 2 == 0 ? 1 : -1, k = n * 37;
            p.piege("Une orque", r, 104, 1, (i, t) -> {
                int q = tour(t, k, 104), l = f[0] + f[2] / 2;
                if (q < 16) { if (q % 4 == 0) i.particules(l - sens * 7, -.6, v + .5, org.bukkit.Effect.SPLASH, 14, .8, 0); if (q % 8 < 5) i.boite(l - sens * 7, -2, v, l - sens * 7, -2, v + 1, CHARBON); if (q == 0) i.son(l - sens * 7, 0, v, Sound.WATER, 1, .6f); return; }
                if (q == 16) i.son(l - sens * 5, 1, v, Sound.SPLASH2, 1, .6f);
                for (int o = 0; o < 7; o++) {
                    double a = (q - 16 - o * 1.6) / 30.0;
                    if (a < 0 || a > 1) continue;
                    int u = l - sens * 7 + sens * (int) Math.round(14 * a), h = -2 + (int) Math.round(16 * a * (1 - a));
                    if (h < 0) continue;
                    i.masse(u, h + 1, v, u, h + 1, v + 1, o == 1 ? QUARTZ : CHARBON).masse(u, h, v, u, h, v + 1, o == 6 ? CHARBON : QUARTZ);
                    if (o == 3) i.bloc(u, h + 2, v, CHARBON);
                }
            });
        }
        decor(c -> {
            Bati b = r.sur(c);
            for (int[] f : FLOES) for (int u = f[0] - 1; u <= f[0] + f[2]; u++) for (int v = f[1] - 1; v <= f[1] + f[3]; v++) { boolean bord = u < f[0] || v < f[1] || u == f[0] + f[2] || v == f[1] + f[3]; for (int e = bord ? -3 : 0; b.y + e > MER - 6; e--) b.bloc(u, e, v, e == 0 ? NEIGE : e < -2 ? GLACE : choix(c, BANQUISE.mur(), u, e, v)); }
        });
    }

    // Les boulets partent des remparts, au-dessus, vers le grand escalier.
    private void boulets(Bati r) {
        Profil h = pente(8, 40, 8);
        droite(r, BOUT, h, 3);
        for (int[] q : BOULETS) p.piege("Un boulet de catapulte", r, 96, 1, (i, t) -> tir(i, q[0] * 3, 26, q[1] + 26, q[0], q[1], h.en(q[1] + 1), 8, tour(t, q[2], 96), 32, PAVE));
        decor(c -> {
            sol(c, r, h, 3, 6, 46, 0, false);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { int n = h.en(v); for (int q = -1; q <= 1; q += 2) { b.boite(q * 5, fond - b.y, v, q * 5, n + (v % 2 == 0 ? 2 : 1), v, v % 8 == 6 ? NOIR : choix(c, FORT.mur(), v, n, q)).bloc(q * 4, n + 1, v, choix(c, FORT.mur(), v, n, q)); if (v % 8 == 6) b.boite(q * 5, n + 3, v, q * 5, n + 4, v, NOIR).bloc(q * 5, n + 5, v, LUEUR); } for (int u = -4; u <= 4; u++) for (int e = fond - b.y; e < n - 1; e++) if (Math.abs(u) == 4) b.bloc(u, e, v, choix(c, FORT.mur(), v, e, u)); }
        });
    }

    private void pontLevis(Bati r) {
        droite(r, BOUT, PLAT, 2);
        int[] t0 = { 9, 21, 33 };
        for (int n = 0; n < 3; n++) { int v = t0[n], k = n * 47; p.piege("Le pont-levis", r, 124, 1, (i, t) -> trappe(i, -2, v, 2, v + 7, 0, tour(t, k, 124), 30, 44, argile(14))); }
        for (int n = 0; n < 3; n++) { int v = new int[] { 18, 30, 42 }[n], k = n * 41 + 20; p.piege("Une herse", r, 76, 1, (i, t) -> herse(i, 2, 0, v, 5, tour(t, k, 76), BARREAU)); }
        decor(c -> {
            sol(c, r, PLAT, 2, 6, 46, 0, false);
            Bati b = r.sur(c);
            for (int v : t0) { b.boite(-2, 0, v, 2, 0, v + 7, CHENE_NOIR).boite(-3, -2, v, 3, -1, v + 7, AIR); for (int q = -1; q <= 1; q += 2) { b.boite(q * 3, 0, v, q * 3, 0, v + 7, NOIR); for (int k = 0; k < 8; k++) b.bloc(q * 3, 1 + k * 3 / 4, v + k, BARREAU); } for (int w = v; w < v + 8; w += 2) b.boite(-2, 0, w, 2, 0, w, SAPIN); }
            for (int v : new int[] { 18, 30, 42 }) {
                for (int u = -5; u <= 5; u++) for (int o = -1; o <= 1; o++) for (int e = fond - b.y; e <= 12; e++) if (e < 1 || Math.abs(u) > 2 || e > 5) if (o == 0 && Math.abs(u) < 3 && e > 5 && e < 10) b.bloc(u, e, v, AIR); else if (e < 12 || (u + o & 1) == 0) b.bloc(u, e, v + o, Math.abs(u) == 5 && e > 0 ? NOIR : e == 6 ? ANDESITE : choix(c, FORT.mur(), u, e, v));
                for (int q = -1; q <= 1; q += 2) b.bloc(q * 4, 4, v - 2, LUEUR).boite(q * 4, 6, v - 2, q * 4, 9, v - 2, laine(11));
            }
        });
    }

    private void lances(Bati r) {
        Profil h = pente(18, 30, 4);
        droite(r, BOUT, h, 2);
        for (int n = 0; n < 9; n++) {
            int v = 8 + n * 4, k = n * 21;
            p.piege("Des lances", r, 52, 1, (i, t) -> {
                int q = tour(t, k, 52), s = h.en(v), l = q < 14 ? 0 : q < 17 ? 1 + (q - 13) : q < 30 ? 5 : 0;
                if (q < 14) { if (q % 4 < 2) for (int e = 1; e <= 3; e++) i.bloc(e == 2 ? 3 : -3, s + e, v, REDSTONE); if (q == 0) i.son(0, s + 1, v, Sound.CLICK, .8f, .5f); return; }
                for (int e = 1; e <= 3 && l > 0; e++) { boolean g = e != 2; i.masse(g ? -2 : 3 - l, s + e, v, g ? l - 3 : 2, s + e, v, SAPIN).bloc(g ? l - 3 : 3 - l, s + e, v, ACIER); }
                if (q == 14) i.son(0, s + 1, v, Sound.IRONGOLEM_THROW, .8f, 1.3f);
            });
        }
        decor(c -> { sol(c, r, h, 2, 6, 46, 9, false); murs(c, r, h, 2, 6, 46, 6, true); plafond(c, r, h, 2, 6, 46, 6, true); for (int n = 0; n < 9; n++) { int v = 8 + n * 4; marque(c, r, h, 2, v, v, argile(14)); for (int q = -1; q <= 1; q += 2) r.sur(c).boite(q * 3, h.en(v) + 1, v, q * 3, h.en(v) + 3, v, CHAUDRON); } });
    }

    // Trois plateformes rondes, des bras de fer au ras du sol.
    private void bras(Bati r) {
        droite(r, BOUT, PLAT, 0);
        for (int n = 0; n < 3; n++) { int v = DISQUES[n], sens = n % 2 == 0 ? 1 : -1, periode = 84 - n * 10, nb = 2 + n % 2; p.piege("Un bras tournant", r, periode, 1, (i, t) -> { for (int k = 0; k < nb; k++) barre(i, 0, 1, v, 1.6, 6, sens * (t / (double) periode + k / (double) nb) * 2 * Math.PI, k == 0 ? ACIER : NOIR); if (t % 14 == 0) i.son(0, 1, v, Sound.MINECART_INSIDE, .4f, 1.6f); }); }
        decor(c -> {
            Bati b = r.sur(c);
            b.boite(-1, 0, 4, 1, 0, 44, ANDESITE).boite(0, -1, 4, 0, -1, 44, NOIR);
            for (int v : DISQUES) {
                c.disque(b.wx(0, v), b.y, b.wz(0, v), 6.4, (x, z, d) -> d > 5.6 ? ANDESITE : d < 1.6 ? NOIR : (int) d % 2 == 0 ? choix(c, FORT.sol(), x, 0, z) : SAPIN);
                for (int e = -1; b.y + e > fond; e--) { double q = Math.max(2.2, 6 + e * .9); int k = e; c.disque(b.wx(0, v), b.y + e, b.wz(0, v), q, (x, z, d) -> choix(c, FORT.mur(), x, k, z)); }
                b.boite(-1, 1, v - 1, 1, 1, v + 1, NOIR).boite(0, 1, v, 0, 5, v, ACIER).boite(-1, 2, v, 1, 2, v, CHAUDRON).bloc(0, 6, v, LUEUR);
            }
        });
    }

    // Sur le rempart, des vantaux hérissés de pointes qui coulissent : l'ouverture se déplace.
    private void portes(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 6; n++) {
            int v = 10 + n * 6, k = n * 29, periode = 80;
            p.piege("Les pointes d'une porte", r, periode, 2, (i, t) -> {
                int q = tour(t, k, periode), o = -3 + Math.min(5, (q < 40 ? q : 79 - q) * 6 / 40);
                if (o > -3) i.masse(-3, 1, v, o - 1, 4, v, CHENE_NOIR);
                if (o < 2) i.masse(o + 2, 1, v, 3, 4, v, CHENE_NOIR);
                for (int e = 1; e <= 4; e++) for (int u = -3; u <= 3; u++) if ((u < o || u > o + 1) && (u + e & 1) == 0) i.bloc(u, e, v, BARREAU);
                if (q % 40 == 0) i.son(o, 1, v, Sound.PISTON_EXTEND, .6f, .5f);
            });
        }
        decor(c -> {
            sol(c, r, PLAT, 3, 6, 46, 0, false);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { for (int q = -1; q <= 1; q += 2) { b.boite(q * 5, fond - b.y, v, q * 5, v % 2 == 0 ? 2 : 1, v, choix(c, FORT.mur(), v, 1, q)).bloc(q * 4, 1, v, choix(c, FORT.mur(), v, 2, q)); for (int e = fond - b.y; e < 0; e++) b.bloc(q * 5, e, v, e == -2 ? ANDESITE : v % 9 == 4 ? NOIR : v % 9 == 0 && e % 7 == -3 ? CLAIE : choix(c, FORT.mur(), v, e, q)); } b.boite(-4, -2, v, 4, -2, v, PIERRE); }
            for (int n = 0; n < 6; n++) { int v = 10 + n * 6; for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v - 1, q * 5, 6, v + 1, BRIQUE).boite(q * 4, 1, v, q * 5, 4, v, NOIR).bloc(q * 4, 7, v, LUEUR); b.boite(-5, 5, v - 1, 5, 6, v + 1, BRIQUE).boite(-3, 5, v, 3, 5, v, ACIER); for (int u = -5; u <= 5; u += 2) b.bloc(u, 7, v - 1, BRIQUE).bloc(u, 7, v + 1, BRIQUE); }
        });
    }

    // Des armures qui font leur ronde autour des piliers de la salle d'armes.
    private void gardes(Bati r) {
        droite(r, BOUT, PLAT, 4);
        int[] centres = { 12, 24, 36 };
        for (int n = 0; n < 3; n++) for (int l = 0; l < 2; l++) {
            int cv = centres[n], k = n * 33 + l * 56, sens = n % 2 == 0 ? 1 : -1;
            p.piege("Un garde du Jarl", r, 112, 2, (i, t) -> {
                int q = Math.floorMod(sens * tour(t, k, 112) / 4, 28), u, v;
                if (q < 6) { u = -3 + q; v = -4; } else if (q < 14) { u = 3; v = -4 + q - 6; } else if (q < 20) { u = 3 - (q - 14); v = 4; } else { u = -3; v = 4 - (q - 20); }
                boolean long1 = q >= 6 && q < 14 || q >= 20;
                i.masse(u, 1, cv + v, u, 2, cv + v, ACIER).masse(u, 3, cv + v, u, 3, cv + v, laine(11)).bloc(u, 4, cv + v, de(Material.PUMPKIN, 1));
                if (long1) i.masse(u - 1, 2, cv + v, u - 1, 2, cv + v, ACIER).masse(u + 1, 2, cv + v, u + 1, 2, cv + v, ACIER); else i.masse(u, 2, cv + v - 1, u, 2, cv + v - 1, ACIER).masse(u, 2, cv + v + 1, u, 2, cv + v + 1, ACIER);
                if (t % 16 == 0) i.son(u, 1, cv + v, Sound.IRONGOLEM_WALK, .7f, .7f);
            });
        }
        decor(c -> {
            sol(c, r, PLAT, 4, 6, 46, 0, false); murs(c, r, PLAT, 4, 6, 46, 9, true); plafond(c, r, PLAT, 4, 6, 46, 9, true);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) for (int q = -1; q <= 1; q += 2) for (int e = fond - b.y; e < -1; e++) b.bloc(q * 5, e, v, v % 6 == 0 ? NOIR : choix(c, FORT.mur(), v, e, q));
            for (int v : centres) { b.boite(-1, 1, v - 1, 1, 9, v + 1, BRIQUE).boite(-1, 4, v - 1, 1, 4, v + 1, LUEUR).boite(0, 1, v - 2, 0, 1, v + 2, ANDESITE).boite(-2, 1, v, 2, 1, v, ANDESITE); for (int[] q : new int[][] { { -3, -4, 3, -4 }, { -3, 4, 3, 4 }, { -3, -4, -3, 4 }, { 3, -4, 3, 4 } }) b.boite(q[0], 0, v + q[1], q[2], 0, v + q[3], laine(11)); }
            for (int v = 9; v < 46; v += 6) for (int q = -1; q <= 1; q += 2) b.boite(q * 5, 4, v, q * 5, 7, v, laine(v % 12 == 9 ? 11 : 0));
        });
    }

    private void beliers(Bati r) {
        droite(r, 36, PLAT, 1);
        for (int n = 0; n < 6; n++) {
            int v = 7 + n * 4, k = n * 29; Bati f = n % 2 == 0 ? r : r.miroir();
            p.piege("Un bélier", f, 72, 1, (i, t) -> {
                int q = tour(t, k, 72), l = q < 12 ? q > 6 ? -1 : 0 : q < 16 ? (q - 11) * 2 : q < 26 ? 8 : Math.max(0, 8 - (q - 26) / 4);
                i.masse(-13 + l, 1, v, -8 + l, 2, v + 1, NOIR).masse(-7 + l, 1, v, -6 + l, 2, v + 1, ACIER).bloc(-7 + l, 3, v, OR).bloc(-7 + l, 3, v + 1, OR);
                if (q == 0) i.son(-6, 1, v, Sound.PISTON_RETRACT, .8f, .5f);
                if (q == 15) i.son(1, 1, v, Sound.ZOMBIE_WOODBREAK, .5f, .7f);
            });
        }
        decor(c -> {
            sol(c, r, PLAT, 1, 6, 39, 14, false);
            Bati b = r.sur(c);
            for (int n = 0; n < 6; n++) { int v = 7 + n * 4, q = n % 2 == 0 ? -1 : 1; b.boite(q * 5, 0, v, q * 13, 0, v + 1, SAPIN).boite(q * 8, 1, v - 1, q * 8, 4, v - 1, NOIR).boite(q * 8, 1, v + 2, q * 8, 4, v + 2, NOIR).boite(q * 8, 4, v - 1, q * 8, 4, v + 2, NOIR).boite(q * 12, 1, v - 1, q * 12, 4, v - 1, NOIR).boite(q * 12, 1, v + 2, q * 12, 4, v + 2, NOIR).boite(q * 12, 4, v - 1, q * 12, 4, v + 2, NOIR).bloc(q * 8, 5, v, LUEUR).boite(q * 3, -1, v, q * 13, -1, v + 1, NOIR); for (int e = -2; b.y + e > fond; e--) b.bloc(q * 10, e, v, NOIR); marque(c, r, PLAT, 1, v, v + 1, argile(14)); }
        });
    }

    // Autour du donjon : l'huile bouillante tombe des mâchicoulis.
    private void escalier(Bati r) {
        p.etape(r, 6, 6, 9, pt(0, 0, 0), pt(0, 3, 11), pt(-22, 9, 11), pt(-22, 15, -11), pt(0, 21, -11), pt(0, 24, 0)).arche(r(-11, 98, 0, 1), 1, 4);
        for (Bati f : cotes) p.bord(f, 1, 2, 20);
        for (int n = 0; n < 9; n++) { Bati f = cotes[n / 3]; int v = 5 + n % 3 * 5, k = n * 26; p.piege("L'huile bouillante", f, 66, 1, (i, t) -> rideau(i, -1, 1, v, v + 1, VOLEE_MARCHES.en(v), VOLEE_MARCHES.en(v) + 5, tour(t, k, 66), 22, de(Material.LAVA))); }
    }

    // Le marteau du Jarl frappe l'enclume : des ondes de choc courent sur le sol, on les saute.
    private void trone(Bati r) {
        p.etape(r, 9, 5, 9, pt(0, 0, 0), pt(-3, 0, 6), pt(-11, 0, 9), pt(-19, 0, 6), pt(-23, 0, -3), pt(-28, 0, -3)).arche(r(17, 98, 0, 0), 2, 4);
        p.piege("L'onde de choc", r(0, 98, 0, 0), 52, 1, (i, t) -> {
            int h = t < 20 ? 3 + t / 3 : t < 24 ? 9 - (t - 19) * 3 / 2 : 3;
            i.boite(-2, h + 1, -1, 2, h + 3, 1, ACIER).boite(-2, h + 2, -1, 2, h + 2, 1, de(Material.LAPIS_BLOCK)); for (int e = h + 4; e < 14; e++) i.bloc(0, e, 0, NOIR);
            if (t == 23) i.son(0, 2, 0, Sound.ANVIL_LAND, 2, .5f).son(0, 2, 0, Sound.EXPLODE, 1, .6f);
            if (t < 24) return;
            double q = 3.5 + (t - 24) * .6;
            for (int u = -17; u <= 17; u++) for (int v = -17; v <= 17; v++) { double d = Math.hypot(u, v); if (d >= q - .5 && d < q + .5 && d < 16.5 && (v > -9 || u > 5)) i.bloc(u, 1, v, VIVE).mort(u, v, u, v, 1.1, 1.9, .1); }
        });
        for (int l = 0; l < 2; l++) { int k = l * 45; p.piege("Un lustre", r(0, 98, 0, 0), 90, 1, (i, t) -> { int[][] q = k == 0 ? new int[][] { { -6, 8 }, { 7, 8 } } : new int[][] { { 1, 11 }, { 12, 2 } }; for (int[] w : q) presse(i, w[1] - 1, w[1] + 1, w[0] - 1, w[0] + 1, 0, 8, 2, tour(t, k, 90), OR, LUEUR); }); }
    }

    // Dernière étape : la passerelle vers la proue, tout ce qu'on a appris dans la forteresse.
    private void proue(Bati r) {
        Profil h = pente(28, 38, 5);
        droite(r, 44, h, 0);
        p.bord(r, 2, 5, 14); p.bord(r, 6, 15, 27); p.bord(r, 2, 28, 40);
        for (int n = 0; n < 2; n++) { int v = 7 + n * 4, k = n * 26; p.piege("Des lances", r, 52, 1, (i, t) -> { int q = tour(t, k, 52), l = q < 14 ? 0 : q < 17 ? q - 13 : q < 30 ? 5 : 0; if (q < 14) { if (q % 4 < 2) i.bloc(-3, 1, v, REDSTONE).bloc(3, 1, v, REDSTONE); return; } if (l > 0) i.masse(-2, 1, v, Math.min(2, l - 3), 2, v, SAPIN); if (q == 14) i.son(0, 1, v, Sound.IRONGOLEM_THROW, .8f, 1.3f); }); }
        p.piege("Un bras tournant", r, 70, 1, (i, t) -> { for (int k = 0; k < 3; k++) barre(i, 0, 1, 21, 1.6, 6, (t / 70.0 + k / 3.0) * 2 * Math.PI, k == 0 ? ACIER : NOIR); });
        for (int n = 0; n < 3; n++) { int v = 28 + n * 4, k = n * 30; p.piege("Une boule de neige", r, 88, 1, (i, t) -> tir(i, n(v), 18, v + 14, 0, v, h.en(v + 1), 5, tour(t, k, 88), 26, NEIGE)); }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, h, 2, -1, 14, 0, true); sol(c, r, h, 2, 27, 43, 0, false);
            for (int e = 0; e > -8; e--) { double q = e == 0 ? 6.4 : 6 + e * .8; int k = e; c.disque(b.wx(0, 21), b.y + e, b.wz(0, 21), q, (x, z, d) -> k == 0 ? d > 5.6 ? ANDESITE : (int) d % 2 == 0 ? BRIQUE : SAPIN : choix(c, FORT.mur(), x, k, z)); }
            b.boite(-1, 1, 20, 1, 1, 22, NOIR).boite(0, 1, 21, 0, 9, 21, ACIER).bloc(0, 10, 21, LUEUR);
            // Le grand drakkar, sa proue à tête de dragon et sa voile, porté par un pilier de glace.
            for (int v = 24; v <= 56; v++) { double q = Math.min(1, (v - 22) / 6.0) * Math.min(1, (58 - v) / 9.0); int l = (int) Math.round(6 * q), y = h.en(v), bas = y - 6 + (int) Math.round(4 * (1 - q)); for (int u = -l; u <= l; u++) for (int e = bas; e <= y; e++) { double k = (e - bas + 1) / (double) (y - bas + 1); if (Math.abs(u) <= l * Math.sqrt(k) && (Math.abs(u) > 2 || e < y || v > 43)) b.bloc(u, e, v, e == y ? CHENE_NOIR : e % 2 == 0 ? SAPIN : NOIR); } if (l > 2) for (int q2 = -1; q2 <= 1; q2 += 2) { b.bloc(q2 * l, y + 1, v, NOIR); if (v % 3 == 0) b.boite(q2 * (l + 1), y, v, q2 * (l + 1), y + 1, v, laine(v % 2 == 0 ? 11 : 4)); } }
            for (int k = 0; k < 12; k++) b.boite(0, 5 + k, 56 + k / 3, 0, 6 + k, 57 + k / 3, NOIR); b.boite(-1, 16, 57, 1, 18, 62, NOIR).boite(-1, 15, 60, 1, 15, 62, SAPIN).bloc(-1, 18, 59, REDSTONE).bloc(1, 18, 59, REDSTONE).boite(0, 19, 57, 0, 20, 58, OR);
            b.boite(-4, 5, 47, -4, 24, 47, NOIR).boite(4, 5, 47, 4, 24, 47, NOIR).boite(-9, 23, 47, 9, 23, 47, NOIR);
            for (int u = -8; u <= 8; u++) for (int e = 12; e <= 22; e++) b.bloc(u, e, 47 + (e - 17) * (e - 17) / -14 + 2, laine(Math.floorMod(u, 4) < 2 ? 11 : 0));
            for (int e = h.en(40) - 7; b.y + e > MER - 8; e--) c.disque(b.wx(0, 40), b.y + e, b.wz(0, 40), 3 + (e < -25 ? (-25 - e) * .5 : 0) + c.bruit(e * .3, 4), (x, z, d) -> d < 2 ? GLACE : VIVE);
        });
    }

    private static int n(int v) { return v % 8 == 0 ? 9 : -9; }

    // Le donjon : une grosse tour carrée, l'escalier autour, la salle ronde du trône en haut sous un toit pointu.
    private void donjon(Chantier c) {
        for (int y = fond - 6; y < 98; y++) for (int x = -9; x <= 9; x++) for (int z = -9; z <= 9; z++) {
            int a = Math.max(Math.abs(x), Math.abs(z)), o = Math.min(Math.abs(x), Math.abs(z));
            if (a > 7) c.bloc(x + dx, y, z, o == 9 || a == 9 && o == 4 ? NOIR : a == 9 && y % 8 == 3 && o < 3 ? y > 76 && o == 1 ? LUEUR : ANDESITE : choix(c, FORT.mur(), x, y, z));
        }
        // Le soubassement, plus large.
        for (int y = fond - 6; y < 71; y++) for (int x = -13; x <= 13; x++) for (int z = -13; z <= 13; z++) { int a = Math.max(Math.abs(x), Math.abs(z)), l = 13 - Math.max(0, y - 66); if (a <= l && a > 9) c.bloc(x + dx, y, z, y == 66 ? ANDESITE : choix(c, FORT.mur(), x, y, z)); }
        Bati d = r(-11, 74, 0, 1).sur(c), f = r(-11, 95, -11, 1).sur(c);
        Profil h0 = pente(1, 9, 3);
        marches(c, d, h0, -2, 12, 0); for (Bati q : cotes) marches(c, q.sur(c), VOLEE_MARCHES, -1, 23, 5); marches(c, f, h0, -1, 9, 0);
        // La salle du trône.
        c.disque(dx, 98, 0, 18.4, (a, z, q) -> { int x = a - dx; return x <= -10 && x >= -12 && z < 1 && z > -13 ? null : q > 17.4 ? ANDESITE : q < 3 ? CHAUDRON : (int) q % 4 == 0 ? laine(11) : choix(c, FORT.sol(), x, 0, z); });
        for (int e = 1; e < 9; e++) { double q = 18.4 - e; int k = e; c.disque(dx, 98 - e, 0, q, (a, z, w) -> { int x = a - dx; return w > q - 1.6 && !(x < -9 && z < 6 && k < 6) && !(x < -9 && x > -14 && Math.abs(z) < 13) && Math.max(Math.abs(x), Math.abs(z)) > 9 && (Math.abs(x) < 6 || Math.abs(z) < 6 || k < 3) && !(Math.abs(z) > 9 && Math.abs(z) < 13 && (k > 2 || z < 0 && x < 4)) && !(x > 9 && x < 13 && k > 2) ? choix(c, FORT.mur(), x, k, z) : null; }); }
        for (int e = 1; e <= 9; e++) { int k = e; c.disque(dx, 98 + e, 0, 18.4, (a, z, q) -> { int x = a - dx; return q < 17.4 || x > 14 && Math.abs(z) < 3 && k < 6 ? null : e(x, z) ? NOIR : k == 9 ? ANDESITE : k > 2 && k < 7 && Math.floorMod(x + 2 * z, 5) < 2 ? verre(3) : choix(c, FORT.mur(), x, k, z); }); }
        for (int e = 0; e < 24; e++) { double q = 19.6 - e * .82; c.disque(dx, 108 + e, 0, q, (x, z, w) -> w > q - 1.7 ? (x + z & 3) == 0 ? CHENE_NOIR : NEIGE : null); }
        c.boite(dx, 131, 0, dx, 138, 0, ACIER); c.bloc(dx, 139, 0, OR);
        for (int z = -12; z <= 1; z++) c.boite(dx - 9, 99, z, dx - 9, 100, z, z % 4 == 0 ? NOIR : CLAIE);
        c.boite(dx - 12, 99, 1, dx - 10, 104, 1, AIR);
        c.boite(dx - 13, 99, -12, dx - 13, 99, 0, CLAIE); c.boite(dx - 12, 99, -13, dx - 9, 99, -13, CLAIE);
        c.boite(dx - 2, 99, -1, dx + 2, 101, 1, ACIER); c.boite(dx - 1, 99, -2, dx + 1, 99, 2, CHAUDRON);
        for (int k = 0; k < 8; k++) { double a = (k + .5) * Math.PI / 4; int x = dx + (int) Math.round(Math.cos(a) * 15.5), z = (int) Math.round(Math.sin(a) * 15.5); c.boite(x, 99, z, x, 106, z, NOIR); c.bloc(x, 103, z, LUEUR); }
        // Le trône, contre le mur du nord.
        c.boite(dx - 3, 99, -16, dx + 3, 99, -12, ANDESITE); c.boite(dx - 1, 100, -15, dx + 1, 105, -15, OR); c.boite(dx - 1, 100, -14, dx + 1, 100, -13, laine(11)); c.boite(dx - 2, 100, -15, dx - 2, 102, -13, OR); c.boite(dx + 2, 100, -15, dx + 2, 102, -13, OR);
        portail(r(-11, 98, 0, 1).sur(c), FORT, 1, 4);
    }

    private static boolean e(int x, int z) { return Math.floorMod((int) Math.round(Math.atan2(z, x) * 36 / Math.PI), 6) == 0; }

    // Une volée de l'escalier du donjon, large de trois, et l'auvent d'où tombe l'huile.
    private void marches(Chantier c, Bati b, Profil h, int v0, int v1, int auvent) {
        for (int v = v0; v <= v1; v++) {
            int n = h.en(v);
            for (int u = -2; u <= 2; u++) { if (Math.abs(u) < 2 || b.vide(u, n, v)) b.bloc(u, n, v, Math.abs(u) == 2 ? ANDESITE : choix(c, FORT.sol(), u, n, v)); if (b.vide(u, n - 1, v)) b.bloc(u, n - 1, v, Math.abs(u) == 2 || v % 4 == 0 ? NOIR : ANDESITE); if (Math.abs(u) < 2 && v > v0 && n > h.en(v - 1)) b.marche(u, n, v, FORT.marche(), Bati.FOND, false); }
            int dehors = Math.max(Math.abs(b.wx(2, 11) - dx), Math.abs(b.wz(2, 11))) > 12 ? 2 : -2;
            if (v > v0 + 2 && v < v1 - 2 && b.vide(dehors, n + 1, v)) b.bloc(dehors, n + 1, v, v % 5 == 0 ? NOIR : MURET);
            if (auvent > 0 && (v == 5 || v == 10 || v == 15)) { for (int o = 0; o < 2; o++) for (int u = -1; u <= 1; u++) b.bloc(u, n + auvent + 1, v + o, CHAUDRON); b.boite(-1, n, v, 1, n, v + 1, argile(14)); }
        }
    }

    // La mer gelée, ses glaces à la dérive, l'île du château et ses pics.
    private void terrain(Chantier c) {
        ile(c, dx, 92, (x, z) -> {
            double m = contour(c, x, z, 89);
            if (m > 1) return null;
            int bas = MER - 9 - (int) ((1 - m) * 22 * (.6 + c.bruit(x * .07, z * .07) * .8));
            double g = c.relief(x * .06 + 5, z * .06);
            int haut = m > .8 ? MER + (int) ((m - .8) * 90 * g * g) + (g > .55 ? 6 : 0) : Math.max(Math.abs(x), Math.abs(z)) < 40 ? MER + (int) (g * 5) : z > -34 && c.bruit(x * .1 + 40, z * .1) > .62 ? MER : MER - 5;
            return new int[] { haut, bas };
        }, NEIGE, GLACE, GLACE);
        for (int x = -92; x <= 92; x++) for (int z = -92; z <= 92; z++) if (contour(c, x, z, 89) <= 1) for (int y = MER - 5; y <= MER - 1; y++) if (c.vide(x + dx, y, z)) c.bloc(x + dx, y, z, EAU);
        for (int k = 0; k < 26; k++) { double a = k * 2.4, q = 24 + k % 4 * 4; int x = (int) Math.round(Math.cos(a) * q), z = (int) Math.round(Math.sin(a) * q); for (int y = MER + 8; y >= MER; y--) if (c.id(x + dx, y, z) == NEIGE.id()) { c.sapin(x + dx, y + 1, z, 6 + k % 5, true); break; } }
    }
}
