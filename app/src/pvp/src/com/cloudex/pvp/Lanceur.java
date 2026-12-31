package com.cloudex.pvp;

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.List;

// Point d'entrée de server.jar, devant PandaSpigot : l'appli lance ses serveurs comme un Paper récent. Un 1.8 s'arrête
// sur « --nogui », et le Cloudex.jar (API 26.x) posé à chaque lancement est à retirer (Garde.java le remplace).
public final class Lanceur {
    public static void main(String[] args) throws Exception {
        List<String> gardes = new ArrayList<>();
        for (String a : args) if (!a.equals("--nogui") && !a.equals("nogui")) gardes.add(a);
        Files.deleteIfExists(Path.of("plugins", "Cloudex.jar"));
        Class.forName("com.hpfxd.pandaspigot.paperclip.Paperclip").getMethod("main", String[].class)
            .invoke(null, (Object) gardes.toArray(new String[0]));
    }
}
