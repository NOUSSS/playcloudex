package com.cloudex.pvp;

import static com.cloudex.pvp.Statue.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Les géants des îles, inventés pour ce serveur (Statue.java les bâtit). Un dessin par personnage : rien
// d'autre ne dépend de ce fichier.
final class Personnages {
    interface Dessin { void faire(Statue s); }

    static final int[] COTES = { -1, 1 };
    static final B CUIVRE = argile(1), TURQUOISE = B.de(Material.PRISMARINE, 1), ABYSSE = B.de(Material.PRISMARINE, 2), ECUME = B.de(Material.PRISMARINE), LAITON = B.de(Material.GOLD_BLOCK), ECORCE = B.de(Material.LOG),
        FEUILLE = B.de(Material.LEAVES, 4), MOUSSE = B.de(Material.MOSSY_COBBLESTONE), OBSIDIENNE = B.de(Material.OBSIDIAN), HUBLOT = B.de(Material.SEA_LANTERN), ARDOISE = argile(9), SABLE = B.de(Material.SANDSTONE, 2);

    // Le Scaphandrier : casque de laiton à hublots, semelles de plomb, une ancre pour arme.
    static void scaphandrier(Statue s) {
        s.jambes(CUIVRE).chaussures(GRIS, 3).pave(-5, 12, -3, 5, 24, 3, CUIVRE).pave(-5.2, 12, -3.2, 5.2, 13.5, 3.2, BRUN).pave(-2.5, 15, 3, 2.5, 20, 3.8, LAITON).boule(0, 17.5, 3.8, 1.5, 1.5, .8, HUBLOT);
        for (int h = 2; h < 12; h += 4) s.pave(-4.3, h, -2.3, 4.3, h + 1, 2.3, BRUN);
        s.pave(-3.5, 13, -6, 3.5, 23, -3, FER).pave(-3.5, 15, -6.3, 3.5, 16, -3, LAITON).pave(-3.5, 20, -6.3, 3.5, 21, -3, LAITON);
        s.tourner(6.5, 22, 0, 20, 14, () -> s.pave(5, 11, -2.3, 9, 24, 2.3, CUIVRE).pave(4.8, 10, -2.5, 9.2, 13, 2.5, BRUN));
        s.tourner(-6.5, 22, 0, 70, -10, () -> s.pave(-9, 11, -2.3, -5, 24, 2.3, CUIVRE).pave(-9.2, 10, -2.5, -4.8, 13, 2.5, BRUN));
        // L'ancre, tenue droite devant lui.
        s.barre(-8.5, 4, 11, -8.5, 34, 11, 1.4, GRIS).pave(-13, 30, 10.4, -4, 31.4, 11.8, BRUN_NOIR).boule(-8.5, 35.5, 11, 1.9, 1.9, .9, GRIS);
        for (int g : COTES) { for (int i = 0; i <= 12; i++) { double a = i / 12.0 * 1.35; s.boule(-8.5 + g * Math.sin(a) * 7, 10 - Math.cos(a) * 7, 11, 1, 1, 1, GRIS); } s.boule(-8.5 + g * 7.6, 10.5, 11, 1.7, 1.4, 1.2, FER); }
        s.rond(0, 24, 25.5, 0, 6, LAITON).boule(0, 30, 0, 6.6, 6.4, 6.6, CUIVRE).rond(0, 29.6, 30.4, 0, 6.9, LAITON);
        s.boule(0, 30, 5.6, 3.9, 3.9, 1.6, LAITON).boule(0, 30, 6.4, 3, 3, 1.4, HUBLOT).pave(-3, 29.7, 7.2, 3, 30.3, 7.9, LAITON).pave(-.3, 27, 7.2, .3, 33, 7.9, LAITON);
        for (int g : COTES) s.boule(g * 6, 30, 1, 1.4, 2.2, 2.2, LAITON).boule(g * 6.7, 30, 1, 1, 1.4, 1.4, HUBLOT);
        s.rond(0, 36, 37.5, 0, 1.8, LAITON);
    }

    // Le Fanal : une lanterne pour tête, un ciré, et une lampe au bout du bras.
    static void fanal(Statue s) {
        s.jambes(ARDOISE).chaussures(BRUN_NOIR, 5).torse(JAUNE).manteau(JAUNE, 3, .5).pave(-4.7, 12, -3.2, 4.7, 13.2, 2.8, BRUN_NOIR);
        for (int h = 6; h < 24; h += 4) s.pave(1, h, 2.4, 2, h + 1, 3, BRUN_NOIR);
        s.tourner(6, 22, 0, 12, 8, () -> s.bras(1, JAUNE, 10, BRUN_NOIR));
        s.tourner(-6, 22, 0, 105, -12, () -> s.bras(-1, JAUNE, 10, BRUN_NOIR));
        s.barre(-8.5, 25, 12, -8.5, 18, 13, .6, GRIS).rond(-8.5, 17, 18.4, 13, 2.4, GRIS).rond(-8.5, 11.5, 17, 13, 2, LUEUR).rond(-8.5, 10.5, 11.5, 13, 2.4, GRIS);
        s.rond(0, 23.5, 25, 0, 6.5, JAUNE).rond(0, 25, 26.5, 0, 5, GRIS).rond(0, 26.5, 34, 0, 4, LUEUR).rond(0, 34, 35, 0, 5.4, GRIS).rond(0, 35, 36.5, 0, 4.2, GRIS).rond(0, 36.5, 38, 0, 2.6, GRIS);
        for (int i = 0; i < 6; i++) { double a = i * Math.PI / 3 + Math.PI / 6; s.barre(Math.cos(a) * 4.6, 26, Math.sin(a) * 4.6, Math.cos(a) * 4.6, 34.5, Math.sin(a) * 4.6, .8, GRIS); }
        for (int g : COTES) s.pave(g * 1.7 - .8, 30, 3.4, g * 1.7 + .8, 32, 4.6, BRUN_NOIR);
        s.pave(-2, 28, 3.4, 2, 28.8, 4.6, BRUN_NOIR);
        for (int i = 0; i <= 12; i++) { double a = i * Math.PI / 12; s.boule(Math.cos(a) * 2.6, 38 + Math.sin(a) * 3, 0, .6, .6, .6, GRIS); }
    }

    // La Vigie : tricorne, longue tresse blanche, manteau turquoise et longue-vue.
    static void vigie(Statue s) {
        s.jambes(BLANC).chaussures(BRUN_NOIR, 6).torse(BLANC).manteau(TURQUOISE, 4, 2).pave(-4.7, 12, -3.2, 4.7, 13.5, 2.8, BRUN).pave(-1, 12, 2.8, 1, 13.8, 3.3, OR);
        for (int h = 15; h < 24; h += 2) for (int g : COTES) s.pave(g * 2.6 - .4, h, 2.4, g * 2.6 + .4, h + .8, 3, OR);
        s.bras(1, TURQUOISE, 9, SOMBRE);
        s.tourner(-6, 22, 0, 118, -22, () -> s.bras(-1, TURQUOISE, 9, SOMBRE));
        s.tete(SOMBRE).cheveux(NEIGE, 26, 24, 0, 0).visage(
            "bbbbbbbbbbbbbbbb", "bbbbbbbbbbbbbbbb", "bbbbbbbbbbbbbbbb", "bbbbbbbbbbbbbbbb", "bbbbb  bbbbbbbbb", "bb        bbbbbb", "b            bbb", "   bbbb  bbbb   ",
            "   bbCb  bCbb   ", "   bbCb  bCbb   ", "                ", "       mm       ", "                ", "    LLLLLLL     ", "      LLL       ", "                ");
        s.barre(-2, 28, 5, -2.6, 28.6, 10, 2.2, LAITON).barre(-2.6, 28.6, 10, -3.4, 29.4, 17, 2.8, BRUN).barre(-3.4, 29.4, 17, -4, 30, 21, 3.4, LAITON);
        for (int i = 0; i < 11; i++) s.boule(5 + Math.sin(i * .5) * .8, 26 - i * 1.7, 1.5 + i % 2 * .5, 1.5 - i * .04, 1.2, 1.4, i % 5 == 4 ? OR : NEIGE);
        s.rond(0, 31.5, 32.5, 0, 6.5, ARDOISE).rond(0, 32.5, 36, 0, 4.6, ARDOISE);
        for (int q = 0; q < 3; q++) { double a = Math.PI / 2 + q * 2 * Math.PI / 3; for (int i = -6; i <= 6; i++) { double e = a + Math.PI + i * .09; s.barre(Math.cos(e) * 6.6, 32, Math.sin(e) * 6.6, Math.cos(e) * 7, 35.5 - Math.abs(i) * .35, Math.sin(e) * 7, .9, i == -6 || i == 6 ? OR : ARDOISE); } }
        s.barre(3, 35, -2, 9, 41, -6, 1.4, TURQUOISE);
    }

    // Le Corsaire des dunes : turban, voile, deux cimeterres levés de part et d'autre.
    static void corsaire(Statue s) {
        s.jambes(SABLE).pave(-4.7, 2, -2.7, 4.7, 9, 2.7, SABLE).chaussures(ORANGE, 1.5).torse(CYAN).manteau(SABLE, 7, 2.5).pave(-4.8, 11.5, -3.2, 4.8, 14.5, 3, ORANGE).pave(-4, 4, 2.7, -2, 13, 3.4, ORANGE);
        for (int g : COTES) s.tourner(g * 6, 22, 0, 65, g * 12, () -> { s.bras(g, SABLE, 7, SOMBRE); s.pave(g * 6 - 2.3, 14, -2.3, g * 6 + 2.3, 15.5, 2.3, OR); });
        for (int g : COTES) for (int i = 0; i < 40; i++) { double t = i / 40.0, u = g * (8 + t * 11 + Math.sin(t * Math.PI) * 3), h = 13 + t * 27, l = .7 + Math.sin(Math.min(1, t * 1.3) * Math.PI * .8) * 1.7, v = 11.5; if (i < 5) s.boule(u, h, v, .9, .9, .9, BRUN_NOIR); else if (i == 5) s.boule(u, h, v, 2, 1.2, 1.4, OR); else s.boule(u, h, v, l, l, .6, i % 9 == 0 ? QUARTZ : FER); }
        s.tete(SOMBRE).visage(
            "                ", "                ", "                ", "                ", "                ", "  mmmm    mmmm  ", "   mmmm  mmmm   ", "   bbbb  bbbb   ",
            "   bbVb  bVbb   ", "                ", "oooooooooooooooo", "CCCCCCCCCCCCCCCC", "CCCCCCCCCCCCCCCC", "CCoCCoCCCCoCCoCC", "CCCCCCCCCCCCCCCC", "CCCCCCCCCCCCCCCC");
        s.pave(-4.5, 23, -4.5, 4.5, 27, 4, CYAN);
        for (int i = 0; i < 6; i++) s.boule(0, 30.5 + i * 1.1, 0, 6 - i * .75, 1.2, 6 - i * .75, i % 2 == 0 ? BLANC : ORANGE);
        s.boule(0, 32.5, 5.6, 1.4, 1.8, .9, OR).boule(0, 32.5, 6.2, .8, 1.1, .7, B.de(Material.EMERALD_BLOCK)).barre(0, 34, 5.5, 1.5, 41, 3, 1, CYAN);
        s.barre(4, 30, -4, 9, 17, -6, 2, BLANC);
    }

    // L'Automate : cuivre et fer, une roue dans le dos, un seul œil.
    static void automate(Statue s) {
        for (int g : COTES) s.pave(g * 2.6 - 1.4, 3, -1.4, g * 2.6 + 1.4, 12, 1.4, GRIS).boule(g * 2.6, 7, 0, 2.2, 2.2, 2.2, LAITON).pave(g * 2.6 - 2.3, 0, -3, g * 2.6 + 2.3, 3, 4, CUIVRE);
        s.pave(-5.5, 12, -3.5, 5.5, 24, 3.5, CUIVRE).pave(-5.7, 12, -3.7, 5.7, 13, 3.7, FER).pave(-5.7, 23, -3.7, 5.7, 24, 3.7, FER).pave(-5.7, 17.5, -3.7, 5.7, 18.3, 3.7, FER);
        s.boule(0, 20.5, 3.6, 2.4, 2.4, .9, FER).boule(0, 20.5, 4.2, 1.6, 1.6, .8, BRAISE);
        for (int i = 0; i < 4; i++) s.pave(-3 + i * 1.7, 14, 3.5, -2 + i * 1.7, 16.5, 4, i % 2 == 0 ? LUEUR : GRIS);
        // La roue dentée.
        for (int i = 0; i < 96; i++) { double a = i * Math.PI / 48; s.boule(Math.cos(a) * 11, 20 + Math.sin(a) * 11, -5.5, 1.3, 1.3, 1.1, LAITON); if (i % 8 < 4) s.boule(Math.cos(a) * 12.8, 20 + Math.sin(a) * 12.8, -5.5, 1, 1, 1, LAITON); }
        for (int q = 0; q < 6; q++) { double a = q * Math.PI / 3; s.barre(0, 20, -5.5, Math.cos(a) * 11, 20 + Math.sin(a) * 11, -5.5, 1.3, CUIVRE); }
        for (int g : COTES) s.tourner(g * 7.5, 22, 0, g < 0 ? 80 : 30, g * 12, () -> {
            s.boule(g * 7.5, 22, 0, 2.8, 2.8, 2.8, LAITON).pave(g * 7.5 - 1.2, 14, -1.2, g * 7.5 + 1.2, 21, 1.2, GRIS).pave(g * 7.5 - 2.4, 8, -2.4, g * 7.5 + 2.4, 14, 2.4, CUIVRE).pave(g * 7.5 - 2.6, 12.5, -2.6, g * 7.5 + 2.6, 13.4, 2.6, FER);
            for (int q = 0; q < 3; q++) { double a = q * 2 * Math.PI / 3; s.barre(g * 7.5 + Math.cos(a) * 1.6, 8, Math.sin(a) * 1.6, g * 7.5 + Math.cos(a) * 3, 5.5, Math.sin(a) * 3, 1.1, FER).barre(g * 7.5 + Math.cos(a) * 3, 5.5, Math.sin(a) * 3, g * 7.5 + Math.cos(a) * 1.2, 2.5, Math.sin(a) * 1.2, 1.1, FER); }
        });
        s.pave(-1.5, 24, -1.5, 1.5, 26, 1.5, GRIS).pave(-4.5, 26, -4, 4.5, 34, 4, CUIVRE).pave(-4.7, 26, -4.2, 4.7, 27, 4.2, FER).pave(-4.7, 33, -4.2, 4.7, 34, 4.2, FER);
        s.boule(0, 30.5, 4, 2.7, 2.7, 1.2, FER).boule(0, 30.5, 4.8, 1.8, 1.8, 1, HUBLOT).pave(-.5, 30, 5.4, .5, 31, 6, NOIR);
        for (int i = 0; i < 6; i++) s.pave(-3 + i, 27.4, 4, -2.5 + i, 28.4, 4.6, NOIR);
        for (int g : COTES) s.rond(g * 3, 34, 38, -2, 1.1, GRIS).rond(g * 3, 38, 39, -2, 1.5, FER).boule(g * 3.4, 41, -2, 1.8, 1.6, 1.8, GRIS_CLAIR).boule(g * 4.4, 44, -2.5, 2.4, 1.8, 2.2, BLANC);
    }

    // La Reine Corail : couronne de corail, robe d'écume, trident.
    static void corail(Statue s) {
        for (int i = 0; i < 14; i++) s.rond(0, i, i + 1, 0, 8.5 - i * .33, i % 4 == 0 ? BLANC : i % 4 == 2 ? ABYSSE : ECUME);
        s.torse(TURQUOISE).pave(-4.2, 12, -2.2, 4.2, 20, 2.3, ABYSSE).pave(-4.3, 19.5, -2.3, 4.3, 20.5, 2.6, OR).boule(0, 22, 2.2, 1.2, 1.2, .8, HUBLOT);
        s.tourner(6, 22, 0, 40, 25, () -> { s.bras(1, TURQUOISE, 12, TURQUOISE); s.pave(3.8, 13.5, -2.2, 8.2, 15, 2.2, OR); });
        s.tourner(-6, 22, 0, 75, -14, () -> { s.bras(-1, TURQUOISE, 12, TURQUOISE); s.pave(-8.2, 13.5, -2.2, -3.8, 15, 2.2, OR); });
        s.barre(-9, 0, 11, -9, 40, 11, 1.2, OR).pave(-13, 39, 10.4, -5, 40.5, 11.6, OR);
        for (int i = -1; i <= 1; i++) { int j = i; s.barre(-9 + j * 3.6, 40, 11, -9 + j * 3.6, j == 0 ? 50 : 47, 11, 1.1, OR).boule(-9 + j * 3.6, j == 0 ? 50 : 47, 11, 1.3, 1.6, .9, ROSE); }
        s.tete(TURQUOISE).visage(
            "                ", "                ", "                ", "                ", "                ", " CCCCC    CCCCC ", "                ", "  nnnnn  nnnnn  ",
            "  nbfb    bfbn  ", "   bfb    bfb   ", "                ", "                ", "     FFFFFF     ", "      FFFF      ", "                ", "                ");
        s.pave(-4.5, 18, -4.8, 4.5, 32.5, -3.8, MAGENTA).pave(-5, 17, -4.6, -4, 32, 1, MAGENTA).pave(4, 17, -4.6, 5, 32, 1, MAGENTA).pave(-4.5, 31, -4.5, 4.5, 33, 4.5, MAGENTA);
        for (int i = 0; i < 9; i++) {
            double a = Math.PI * i / 8, l = 6 + (i % 2) * 3.5, u = Math.cos(a), w = .35 + Math.sin(a);
            B b = i % 3 == 0 ? ORANGE : i % 3 == 1 ? ROSE : ROUGE;
            s.barre(u * 4, 32.5, 0, u * 7, 33 + w * l, 0, 1.3, b).barre(u * 5.5, 32.8 + w * l * .5, 0, u * 5.5 + 2.2, 34 + w * l * .8, 1, .9, b).barre(u * 5.5, 32.8 + w * l * .5, 0, u * 5.5 - 2.2, 34 + w * l * .7, -1, .9, b);
        }
        for (int g : COTES) s.barre(g * 4, 28, 0, g * 8, 31, -1.5, 1, ROSE).barre(g * 4, 27, 0, g * 8, 27, -1.5, 1, ROSE);
    }

    // Grand-Givre : l'ours blanc du cap, capitaine en manteau bleu nuit, hache de glace.
    static void ours(Statue s) {
        for (int g : COTES) s.pave(g * 3.4 - 2.6, 0, -3, g * 3.4 + 2.6, 11, 3, NEIGE).pave(g * 3.4 - 2.8, 0, -3, g * 3.4 + 2.8, 2, 4.5, NEIGE);
        s.boule(0, 17, 0, 8.5, 8.5, 6, NEIGE);
        s.pave(-8.7, 5, -6.5, 8.7, 24, -4, BLEU).pave(-9, 5, -5, -5.5, 24, 5, BLEU).pave(5.5, 5, -5, 9, 24, 5, BLEU).pave(-9, 5, -6.5, 9, 6, 5.2, OR).pave(-5.5, 5, -3.9, 5.5, 6, 5.3, NEIGE);
        s.pave(-9.2, 12, -6.7, 9.2, 13.8, 6.4, BRUN_NOIR).pave(-1.6, 11.6, 6, 1.6, 14.2, 7.2, OR);
        for (int i = 0; i < 30; i++) { double a = i * Math.PI / 15; s.boule(Math.cos(a) * 8, 24.5, Math.sin(a) * 5.5, 2, 1.7, 1.8, i % 3 == 0 ? GRIS_CLAIR : BLANC); }
        s.tourner(10, 22, 0, 20, 14, () -> s.pave(8, 13, -3, 13, 24, 3, BLEU).pave(8.2, 8, -2.8, 12.8, 13, 2.8, NEIGE).pave(7.9, 13, -3.2, 13.1, 14, 3.2, OR));
        s.tourner(-10, 22, 0, 85, -6, () -> s.pave(-13, 13, -3, -8, 24, 3, BLEU).pave(-12.8, 8, -2.8, -8.2, 13, 2.8, NEIGE).pave(-13.1, 13, -3.2, -7.9, 14, 3.2, OR));
        s.barre(-11.5, 4, 13, -11.5, 44, 13, 1.6, BRUN_NOIR);
        for (int g : COTES) for (int i = 0; i < 14; i++) { double e = 1.5 + i * .4; s.pave(-11.5 + g * (1 + i * .5) - .4, 39 - e, 12.3, -11.5 + g * (1 + i * .5) + .4, 39 + e, 13.7, i > 10 ? B.de(Material.STAINED_GLASS, 3) : GLACE); }
        s.boule(0, 30.5, 1, 6.5, 6, 6, NEIGE).boule(0, 28.3, 6.5, 3.1, 2.4, 3, BLANC).boule(0, 29.8, 9, 1.3, 1, .9, NOIR).pave(-1.6, 26.8, 8.8, 1.6, 27.4, 9.4, NOIR);
        for (int g : COTES) s.boule(g * 5, 35.5, 0, 2, 2.2, 1.3, NEIGE).boule(g * 5, 35.5, .9, 1.1, 1.2, .9, ROSE).boule(g * 2.6, 31.8, 6.2, .9, 1.1, .9, NOIR);
        s.barre(4.2, 34, 5, 1.6, 30, 6.8, .7, LEVRE);
        s.rond(0, 35.5, 36.6, 0, 6, BLEU).rond(0, 36.6, 39, 0, 4.6, BLEU).rond(0, 36.6, 37.3, 0, 4.9, OR).boule(0, 38, 4.6, 1.2, 1.2, .8, OR);
    }

    // Braise : le golem du volcan, fêlé de lave, une masse sur l'épaule.
    static void braise(Statue s) {
        B lave = B.de(Material.NETHERRACK);
        for (int g : COTES) s.pave(g * 3.6 - 2.8, 0, -3, g * 3.6 + 2.8, 6, 3.4, OBSIDIENNE).pave(g * 3.3 - 2.1, 6, -2.2, g * 3.3 + 2.1, 12, 2.2, CHARBON).pave(g * 3.3 - 2.3, 6, -2.4, g * 3.3 + 2.3, 6.8, 2.4, LUEUR);
        s.boule(0, 18.5, 0, 9, 8, 5.5, OBSIDIENNE).boule(0, 13, 0, 5.5, 3, 4, CHARBON);
        s.boule(0, 19, 4.4, 2.6, 2.6, 1.6, LUEUR).boule(0, 19, 5.4, 1.5, 1.5, 1.2, BRAISE);
        for (int i = 0; i < 9; i++) { double a = i * 2 * Math.PI / 9 + .3; double u = 0, h = 19; for (int q = 1; q <= 5; q++) { double u1 = Math.cos(a + (q % 2 - .5) * .5) * q * 1.6, h1 = 19 + Math.sin(a + (q % 2 - .5) * .5) * q * 1.4; double d = u1 * u1 / 81 + (h1 - 19) * (h1 - 19) / 64, v = 5.5 * Math.sqrt(Math.max(0, 1 - d)); s.barre(u, h, v + .3, u1, h1, v + .3, .8, q % 2 == 0 ? ORANGE : LUEUR); u = u1; h = h1; } }
        for (int g : COTES) s.boule(g * 10, 23.5, 0, 4, 3.6, 4, CHARBON).barre(g * 10, 26, 0, g * 12.5, 32, -1, 1.8, OBSIDIENNE).barre(g * 8, 26, -1, g * 8.5, 31, -2, 1.4, OBSIDIENNE);
        s.tourner(11, 22, 0, 25, 10, () -> s.pave(9.4, 13, -1.6, 12.6, 21, 1.6, CHARBON).pave(8, 5, -3.2, 14, 13.5, 3.2, OBSIDIENNE).pave(7.8, 12.6, -3.4, 14.2, 13.6, 3.4, LUEUR).pave(7.8, 8.5, -3.4, 14.2, 9.2, 3.4, ORANGE));
        s.tourner(-11, 22, 0, 95, -6, () -> s.pave(-12.6, 13, -1.6, -9.4, 21, 1.6, CHARBON).pave(-14, 7, -3.2, -8, 13.5, 3.2, OBSIDIENNE).pave(-14.2, 12.6, -3.4, -7.8, 13.6, 3.4, LUEUR));
        s.barre(-12, 14, 13.5, -12, 42, 13.5, 1.9, BRUN_NOIR).pave(-19, 40, 9.5, -5, 48, 17.5, OBSIDIENNE).pave(-19.3, 43.5, 9.2, -4.7, 44.6, 17.8, LUEUR).pave(-13, 40, 9.2, -11, 48.3, 17.8, lave);
        s.boule(0, 29.5, 1, 5, 4.6, 4.8, CHARBON).pave(-4, 25, 1, 4, 27.4, 6, OBSIDIENNE).pave(-3.4, 27.2, 4.6, 3.4, 28, 6.2, LUEUR);
        for (int g : COTES) s.barre(g * 3.4, 31.2, 4.6, g * 1.2, 30, 5.6, 1.2, LUEUR);
        for (int i = 0; i < 16; i++) { double a = i * 2.4, r = 1 + i % 4; s.barre(Math.cos(a) * r, 33, Math.sin(a) * r, Math.cos(a) * r * 1.5, 37 + i % 5 * 1.4, Math.sin(a) * r * 1.5, 1.1, i % 3 == 0 ? JAUNE : i % 3 == 1 ? ORANGE : ROUGE); }
    }

    // Maître Héron : masque d'oiseau, chapeau de roseaux, longue lame courbe au bout d'une hampe.
    static void heron(Statue s) {
        B paille = B.de(Material.HAY_BLOCK), nuit = argile(11);
        for (int i = 0; i < 12; i++) s.pave(-4.6 - (12 - i) * .12, i, -2.6, 4.6 + (12 - i) * .12, i + 1, 2.8, i == 1 ? CIEL : nuit);
        s.torse(BLANC).pave(-4.4, 12, -2.4, 4.4, 15, 2.6, CIEL).pave(-4.6, 13, -2.6, 4.6, 13.8, 2.9, NOIR);
        for (int i = 0; i < 9; i++) for (int g : COTES) s.pave(g * i * .42 - .5, 15 + i, 1.8, g * i * .42 + .5, 16 + i, 2.6, nuit);
        s.tourner(6, 22, 0, 55, 0, () -> s.pave(3.6, 13.5, -3.5, 8.4, 24, 3, BLANC).pave(3.5, 13.5, -3.6, 8.5, 14.5, 3.1, CIEL).pave(4.6, 11, -1.4, 7.4, 13.5, 1.4, NOIR));
        s.tourner(-6, 22, 0, 80, -20, () -> s.pave(-8.4, 13.5, -3.5, -3.6, 24, 3, BLANC).pave(-8.5, 13.5, -3.6, -3.5, 14.5, 3.1, CIEL).pave(-7.4, 11, -1.4, -4.6, 13.5, 1.4, NOIR));
        s.barre(14, 4, 7, -12, 33, 13, 1.1, BRUN_NOIR).boule(-12, 33, 13, 1.7, 1.4, 1.5, OR);
        for (int i = 0; i < 26; i++) { double t = i / 26.0; s.boule(-12.5 - t * 10 + t * t * 5, 34 + t * 16, 13 + t * 2, 1.8 * (1 - t * .7), 1, .7, i % 7 == 6 ? QUARTZ : FER); }
        s.tete(BLANC).visage(
            "                ", "                ", "                ", "                ", "                ", "nn            nn", "nnnn        nnnn", " nnnnn    nnnnn ",
            "  nnjjn  njjnn  ", "   njjn  njjn   ", "    nn    nn    ", "                ", "                ", "                ", "                ", "                ");
        s.barre(0, 27.3, 4, 0, 26, 8, 2, ORANGE).barre(0, 26, 8, 0, 24.3, 12.5, 1.2, ORANGE).barre(0, 24.3, 12.5, 0, 23.5, 15, .7, BRUN);
        for (int i = 0; i < 7; i++) s.rond(0, 30.5 + i, 31.5 + i, 0, 11 - i * 1.65, i == 0 ? BRUN : paille);
        for (int g : COTES) s.barre(g * 4.4, 30, 2, g * 5, 20, 3, .6, ROUGE);
        for (int i = 0; i < 3; i++) s.barre(0, 34, -3, -3 + i * 3, 40 - Math.abs(i - 1) * 2, -13, 1, i == 1 ? NOIR : BLANC);
    }

    // Boulet : la canonnière. Un canon de cuivre à l'épaule, deux couettes rousses, salopette rayée.
    static void boulet(Statue s) {
        s.jambes(BLEU).chaussures(BRUN, 4).pave(-5, 12, -2.8, 5, 24, 2.8, BLANC);
        for (int h = 13; h < 24; h += 3) s.pave(-5.1, h, -2.9, 5.1, h + 1.5, 2.9, VERT);
        s.pave(-3.5, 12, 2.6, 3.5, 20, 3.4, BLEU).pave(-5.3, 11.5, -3, 5.3, 13, 3.2, BRUN_NOIR);
        for (int g : COTES) s.pave(g * 3 - .7, 20, 2.6, g * 3 + .7, 24.3, 3.4, BLEU).boule(g * 3, 19.6, 3.6, .8, .8, .7, OR);
        s.tourner(6.5, 22, 0, 150, -10, () -> s.pave(5, 18, -2, 9, 24, 2, VERT).pave(5, 11, -2, 9, 18, 2, HALE).pave(4.8, 11, -2.2, 9.2, 13, 2.2, BRUN));
        s.tourner(-6.5, 22, 0, 60, -25, () -> s.pave(-9, 18, -2, -5, 24, 2, VERT).pave(-9, 11, -2, -5, 18, 2, HALE).pave(-9.2, 11, -2.2, -4.8, 13, 2.2, BRUN));
        s.boule(-11.5, 13, 9.5, 4, 4, 4, CHARBON).barre(-11.5, 17, 9.5, -10, 20, 10, .7, BLANC).boule(-9.8, 20.6, 10, .9, .9, .9, LUEUR);
        for (int i = 0; i < 52; i++) { double t = i / 52.0, r = i > 47 ? 4 : 3.3 - t * .5; int q = i; B b = q % 13 < 2 || q > 47 ? LAITON : CUIVRE; double v = -12 + t * 32, h = 28 + t * 2; for (double a = 0; a < Math.PI * 2; a += .12) for (double e = q < 3 ? 0 : r - 1; e < r; e += .5) s.boule(10.5 + Math.cos(a) * e, h + Math.sin(a) * e, v, .3, .3, .5, b); }
        s.boule(10.5, 30, 18.5, 2.2, 2.2, .8, NOIR);
        s.tete(HALE).cheveux(CUIVRE, 27, 24, 0, 0).visage(
            "aaaaaaaaaaaaaaaa", "aaaaaaaaaaaaaaaa", "aaaaaaaaaaaaaaaa", "aaaaaaa   aaaaaa", "aaaa         aaa", "aa            aa", "   aaaa  aaaa   ", "                ",
            "   bbbb  bbbb   ", "   bbvb  bvbb   ", "   bbvb  bvbb   ", "  L  L    L  L  ", "       LL       ", "   nnnnnnnnnn   ", "   nbbbbbbbbn   ", "    nnnnnnnn    ");
        for (int g : COTES) { s.boule(g * 5.5, 30, -1, 1.3, 1.3, 1.3, VERT); for (int i = 0; i < 6; i++) s.boule(g * (6.5 + i * .5), 28.5 - i * 1.9, -1, 2 - i * .15, 1.7, 2 - i * .15, CUIVRE); }
        s.pave(-4.8, 30.4, -4.8, 4.8, 31.8, 4.9, VERT);
        for (int g : COTES) s.boule(g * 2.1, 31.6, 5.2, 1.7, 1.5, .8, LAITON).boule(g * 2.1, 31.6, 5.7, 1.1, 1, .7, HUBLOT);
    }

    // Vieille-Branche : l'arbre qui marche, barbe de mousse et nid sur la tête.
    static void sylve(Statue s) {
        for (int g : COTES) { s.barre(g * 3, 12, 0, g * 4, 3, 0, 4.4, ECORCE); for (int q = -1; q <= 1; q++) s.barre(g * 4, 2.5, 0, g * 4 + q * 3.5, 0, 4, 1.8, ECORCE); }
        for (int h = 10; h < 34; h++) s.rond(0, h, h + 1, 0, 5.6 + Math.sin(h * .55) * .7 - (h > 24 ? .6 : 0), h % 7 == 0 ? BRUN : ECORCE);
        for (int i = 0; i < 40; i++) { double a = i * 2.4, h = 10 + i * .55; s.boule(Math.cos(a) * 5.4, h, Math.sin(a) * 5.4, 1.4, 1.2, 1.4, i % 3 == 0 ? MOUSSE : FEUILLE); }
        for (int g : COTES) {
            s.boule(g * 2.4, 29, 5, 1.8, 1.8, 1.3, BRUN_NOIR).boule(g * 2.4, 29, 5.8, 1, 1, 1, LUEUR).barre(g * 4.4, 32.4, 4.8, g * 1, 31, 6, 1.3, BRUN);
            s.barre(g * 5, 22, 0, g * 13, 19, 3, 3.2, ECORCE).barre(g * 13, 19, 3, g * 13, g < 0 ? 30 : 9, 9, 2.6, ECORCE);
            for (int q = -1; q <= 1; q++) s.barre(g * 13, g < 0 ? 30 : 9, 9, g * 13 + q * 3, g < 0 ? 35 : 4.5, 11, 1.2, ECORCE);
            s.boule(g * 9, 23, 1, 3, 2, 3, FEUILLE);
        }
        s.boule(-13, 36, 11, 1.8, 2.4, 1.8, LUEUR);
        s.boule(0, 26.5, 6, 1.2, 1.8, 1.8, BRUN).pave(-2.6, 22.8, 4.8, 2.6, 23.8, 6.2, BRUN_NOIR);
        for (int i = 0; i < 60; i++) { double u = -4 + i % 10 * .9, l = i / 10; s.boule(u, 22.5 - l * 1.7 - (4 - Math.abs(u)) * .5, 5.2 + l % 2 * .4, 1, 1.3, 1, i % 4 == 0 ? VERT : i % 4 == 1 ? CITRON : FEUILLE); }
        for (int i = 0; i < 9; i++) { double a = i * 2 * Math.PI / 9; s.barre(Math.cos(a) * 3, 33, Math.sin(a) * 3, Math.cos(a) * 9, 40 + i % 3 * 2, Math.sin(a) * 9, 1.6, ECORCE).boule(Math.cos(a) * 9.5, 41 + i % 3 * 2, Math.sin(a) * 9.5, 4, 2.8, 4, FEUILLE); }
        s.boule(0, 41, 0, 6, 3.5, 6, FEUILLE).rond(0, 44, 45.5, 0, 4, PAILLE);
        for (int i = 0; i < 3; i++) s.boule(-1.6 + i * 1.6, 46, i % 2, 1, 1.3, 1, CIEL);
    }

    // Pince-d'Or : le crabe cuirassé, une pince énorme, une petite.
    static void crabe(Statue s) {
        B carapace = argile(14), ventre = argile(4);
        for (int g : COTES) for (int i = 0; i < 3; i++) { double v = -4 + i * 4; s.barre(g * 7, 11, v, g * 15, 15 - i, v * 1.5, 2, carapace).barre(g * 15, 15 - i, v * 1.5, g * 18, 0, v * 2, 1.5, ROUGE); }
        s.boule(0, 14, 0, 11.5, 7.5, 8, carapace).boule(0, 11.5, 2, 9, 5.5, 7, ventre).boule(0, 19, -1, 9, 4, 6.5, ROUGE);
        for (int i = 0; i < 9; i++) { double a = Math.PI * i / 8; s.barre(Math.cos(a) * 9.5, 15 + Math.sin(a) * 5.5, -1, Math.cos(a) * 13, 17 + Math.sin(a) * 8, -2, 1.5, OR); }
        for (int g : COTES) s.barre(g * 3, 20, 4, g * 3.6, 27, 6, 1.4, carapace).boule(g * 3.6, 28.5, 6, 2.2, 2.2, 2.2, BLANC).boule(g * 3.6, 28.5, 7.7, 1.2, 1.3, .9, NOIR);
        s.pave(-3.5, 14, 7.6, 3.5, 15, 9, NOIR).barre(-3, 14.5, 8.5, -1, 12, 9.5, 1, ROUGE).barre(3, 14.5, 8.5, 1, 12, 9.5, 1, ROUGE);
        // La grande pince, levée, plaquée d'or ; la petite, devant.
        s.barre(-10, 16, 3, -18, 22, 7, 3, carapace).barre(-18, 22, 7, -15, 31, 10, 3, carapace).boule(-15, 35, 10, 5.5, 6, 3.6, ROUGE).pave(-20.5, 32, 6.6, -9.5, 34, 13.4, OR);
        for (int i = 0; i <= 14; i++) { double t = i / 14.0; s.boule(-19 - Math.sin(t * 2.2) * 2.5 + t * 3, 38 + t * 11, 10, 2.4 - t * 1.6, 1.6, 2 - t * 1.2, i > 10 ? OR : ROUGE).boule(-11 + Math.sin(t * 2.2) * 2.5 - t * 3, 38 + t * 9, 10, 2.2 - t * 1.5, 1.6, 2 - t * 1.2, i > 10 ? OR : ROUGE); }
        s.barre(10, 15, 3, 16, 13, 9, 2.4, carapace).boule(16, 13, 12, 3, 2.6, 3.6, ROUGE).barre(14.8, 13, 14, 15, 14, 19, 1.4, ROUGE).barre(17.4, 13, 14, 17, 12.4, 19, 1.4, ROUGE);
        s.rond(0, 22, 23.2, 0, 4, OR);
        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; s.barre(Math.cos(a) * 3.6, 23, Math.sin(a) * 3.6, Math.cos(a) * 4, 26, Math.sin(a) * 4, 1, OR); }
    }

    // L'Amiral Ara : plumes de toutes les couleurs, bicorne et sabre d'abordage.
    static void ara(Statue s) {
        for (int g : COTES) { s.barre(g * 2.6, 10, 0, g * 2.6, 1, 0, 1.8, ORANGE); for (int q = -1; q <= 1; q++) s.barre(g * 2.6, .6, 0, g * 2.6 + q * 2, .6, 4, 1.2, ORANGE); }
        s.boule(0, 17, 0, 6.5, 8.5, 5, CITRON).boule(0, 17, 1.4, 5, 7.6, 4.4, JAUNE);
        s.pave(-6.8, 7, -5.5, 6.8, 24, -3, VIOLET).pave(-7, 7, -4.5, -4.5, 24, 4, VIOLET).pave(4.5, 7, -4.5, 7, 24, 4, VIOLET).pave(-7.1, 7, -5.6, 7.1, 8, -2.9, OR);
        for (int h = 10; h < 23; h += 3) for (int g : COTES) s.boule(g * 4.4, h, 4.3, .8, .8, .7, OR);
        for (int i = 0; i < 7; i++) s.barre(-3 + i, 9, -5, -6 + i * 2, -4 + i % 2 * 3, -13, 1.5, i % 3 == 0 ? ROUGE : i % 3 == 1 ? CIEL : JAUNE);
        // Les ailes : l'une ouverte, l'autre tient le sabre.
        for (int i = 0; i < 12; i++) { double t = i / 11.0; s.barre(7 + t * 9, 23 + t * 5, -1, 8 + t * 15, 9 + t * 13, -2, 1.8, i % 4 == 0 ? ROUGE : i % 4 == 1 ? JAUNE : i % 4 == 2 ? CITRON : CIEL); }
        s.barre(-6.5, 22, 0, -12, 16, 7, 3, CITRON).barre(-12, 16, 7, -11, 20, 12, 2.4, CIEL);
        for (int i = 0; i < 34; i++) { double t = i / 34.0; s.boule(-11 - Math.sin(t * 1.4) * 5 + t * 2, 22 + t * 24, 12 + t * 2, 1.5 - t * .8, .9, .6, i % 9 == 8 ? QUARTZ : FER); }
        s.boule(-11, 21.5, 12, 2.6, 1, 2, OR);
        s.boule(0, 29, 0, 5.2, 5.4, 5.2, CITRON);
        for (int g : COTES) s.boule(g * 3, 29.8, 3.2, 2.2, 2.4, 1.8, BLANC).boule(g * 3.2, 30, 4.7, 1, 1.1, .8, NOIR);
        for (int i = 0; i <= 12; i++) { double t = i / 12.0; s.boule(0, 29.6 - t * t * 5, 4.8 + Math.sin(t * 2.2) * 4.5, 2 - t * 1.2, 1.8 - t * .7, 1.6 - t * .6, i > 9 ? NOIR : GRIS); }
        s.boule(0, 25.4, 5.2, 1.3, .9, 1.6, NOIR);
        for (int i = -17; i <= 17; i++) { double u = i * .5, a = Math.abs(u) / 8.5; s.pave(u - .3, 33 + a, -2 + a, u + .3, 38.5 - a * a * 4, 3 - a, ROUGE).pave(u - .3, 38 - a * a * 4, -2.2 + a, u + .3, 38.8 - a * a * 4, 3.2 - a, OR); }
        s.boule(0, 35.5, 3.2, 1.5, 1.5, .8, OR).barre(3, 37, 0, 8, 44, -4, 1.4, CIEL).barre(2, 37, 0, 4, 45, -5, 1.4, JAUNE);
    }
}
