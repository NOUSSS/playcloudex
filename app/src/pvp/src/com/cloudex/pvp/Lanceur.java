package com.cloudex.pvp;

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;

// Point d'entrée de server.jar, devant celui de PandaSpigot. L'appli lance tous ses serveurs comme un Paper
// récent, ce qu'un 1.8 ne supporte pas :
//   - « --nogui » n'existait pas : le serveur affichait son aide et s'arrêtait ;
//   - le plugin Cloudex.jar (API 26.x), posé avant chaque lancement, est retiré : Garde.java le remplace.
public final class Lanceur {
    public static void main(String[] args) throws Exception {
        List<String> gardes = new ArrayList<>();
        for (String a : args) if (!a.equals("--nogui") && !a.equals("nogui")) gardes.add(a);
        Files.deleteIfExists(Path.of("plugins", "Cloudex.jar"));
        Class.forName("com.hpfxd.pandaspigot.paperclip.Paperclip").getMethod("main", String[].class)
            .invoke(null, (Object) gardes.toArray(new String[0]));
    }
}
