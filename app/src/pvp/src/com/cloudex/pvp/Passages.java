package com.cloudex.pvp;

import java.util.LinkedHashMap;
import java.util.Map;
import org.bukkit.Location;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Player;

// Les portes cachées de la carte, dans une partie : un clic droit dessus, d'un côté ou de l'autre, les ouvre un
// instant. Pour tous les modes qui s'y jouent : appeler clic() et tic(), rien d'autre.
final class Passages {
    static final int DUREE = 60;   // tics d'ouverture

    private static final class Porte { final int[] id = new int[2]; final byte[] data = new byte[2]; int reste; }

    final Combat c;
    private final Map<Cachette.Passage, Porte> ouvertes = new LinkedHashMap<>();

    Passages(Combat c) { this.c = c; }

    private Block bloc(Cachette.Passage p, int h) { return c.terrain.monde.getBlockAt(c.terrain.ox + p.x(), p.y() + h, c.terrain.oz + p.z()); }

    // Vrai si ce bloc était une porte cachée.
    boolean clic(Block b) {
        if (b == null) return false;
        for (Cachette.Passage p : c.terrain.carte.cachette.passages) {
            if (b.getX() != c.terrain.ox + p.x() || b.getZ() != c.terrain.oz + p.z() || b.getY() < p.y() || b.getY() > p.y() + 1) continue;
            if (ouvertes.containsKey(p)) return true;
            Porte o = new Porte();
            o.reste = DUREE;
            for (int h = 0; h < 2; h++) { Block x = bloc(p, h); o.id[h] = x.getTypeId(); o.data[h] = x.getData(); x.setTypeIdAndData(0, (byte) 0, false); }
            ouvertes.put(p, o);
            c.terrain.monde.playSound(b.getLocation().add(.5, .5, .5), Sound.PISTON_EXTEND, .6f, .7f);
            return true;
        }
        return false;
    }

    // Une porte ne se referme jamais sur quelqu'un.
    void tic() {
        ouvertes.entrySet().removeIf(e -> {
            Cachette.Passage p = e.getKey();
            if (--e.getValue().reste > 0 || occupe(p)) return false;
            for (int h = 0; h < 2; h++) bloc(p, h).setTypeIdAndData(e.getValue().id[h], e.getValue().data[h], false);
            c.terrain.monde.playSound(bloc(p, 0).getLocation().add(.5, .5, .5), Sound.PISTON_RETRACT, .6f, .7f);
            return true;
        });
    }

    private boolean occupe(Cachette.Passage p) {
        for (Player j : c.presents()) {
            Location l = j.getLocation();
            if (Math.abs(c.terrain.x(l) - p.x() - .5) < .85 && Math.abs(c.terrain.z(l) - p.z() - .5) < .85 && l.getY() > p.y() - 1.9 && l.getY() < p.y() + 2) return true;
        }
        return false;
    }
}
