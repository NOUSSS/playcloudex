package com.cloudex.pvp;

import java.io.DataInputStream;
import java.io.File;
import java.io.FileInputStream;
import java.util.zip.GZIPInputStream;

// Les décors propres à un serveur : plugins/PVP/decors/<carte>.gz (ou lobby.gz), posés par-dessus ceux du plugin. Le
// fichier : le nombre de blocs, puis x, y, z, matière et variante de chacun (int, puis cinq short).
final class Ajouts {
    static void poser(Chantier c, int borneX, int borneZ, File dossier, String carte, java.util.logging.Logger journal) {
        File f = new File(dossier, "decors/" + carte + ".gz");
        if (!f.isFile()) return;
        try (DataInputStream l = new DataInputStream(new java.io.BufferedInputStream(new GZIPInputStream(new FileInputStream(f))))) {
            int n = l.readInt(), refuses = 0;
            for (int i = 0; i < n; i++) { int x = l.readShort(), y = l.readShort(), z = l.readShort(), id = l.readShort(), d = l.readShort(); if (c.enJeu(x, y, z) || Math.abs(x) > borneX || Math.abs(z) > borneZ || y < 1 || y > 255) refuses++; else c.bloc(x, y, z, new Chantier.B(id, d)); }
            journal.info("Décor ajouté sur " + carte + " : " + (n - refuses) + " blocs, " + refuses + " refusés (dans le jeu ou hors de la carte).");
        } catch (Exception e) { journal.warning("Décor " + f.getName() + " illisible : " + e); }
    }
}
