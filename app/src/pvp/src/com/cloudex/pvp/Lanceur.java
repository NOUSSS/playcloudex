package com.cloudex.pvp;

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;

// Point d'entrée de server.jar (construire.sh le met devant celui de PandaSpigot). L'appli Cloudex
// lance tous ses serveurs Minecraft comme un Paper récent ; un 1.8 ne le supporte pas tel quel :
//   - « --nogui » n'existait pas : le serveur affichait son aide et s'arrêtait ;
//   - l'appli pose son plugin Cloudex.jar (API 26.x) avant chaque lancement : il ne se charge pas ici.
//     Ce plugin-ci fait la garde d'entrée à sa place (Garde.java) et l'autre est retiré.
// Rien à changer dans l'appli, donc rien à mettre à jour chez les potes pour qu'ils hébergent.
public final class Lanceur {
    public static void main(String[] args) throws Exception {
        List<String> gardes = new ArrayList<>();
        for (String a : args) if (!a.equals("--nogui") && !a.equals("nogui")) gardes.add(a);
        Files.deleteIfExists(Path.of("plugins", "Cloudex.jar"));
        Class.forName("com.hpfxd.pandaspigot.paperclip.Paperclip").getMethod("main", String[].class)
            .invoke(null, (Object) gardes.toArray(new String[0]));
    }
}
