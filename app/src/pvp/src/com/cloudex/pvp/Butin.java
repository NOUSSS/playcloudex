package com.cloudex.pvp;

import static com.cloudex.pvp.Mode.*;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Random;
import org.bukkit.Material;
import org.bukkit.inventory.Inventory;
import org.bukkit.inventory.ItemStack;

// Ce qu'il y a dans les coffres du Skywars. Le hasard ne décide pas de tout : chaque îlot a de quoi se battre,
// se protéger, bâtir et manger, et le galion a toujours ses épées et son armure en diamant.
final class Butin {
    static final String[] PIECES = { "HELMET", "CHESTPLATE", "LEGGINGS", "BOOTS" };
    final Random h;

    Butin(Random h) { this.h = h; }

    boolean chance(double p) { return h.nextDouble() < p; }
    int entre(int a, int b) { return a + h.nextInt(b - a + 1); }
    @SafeVarargs final <T> T un(T... t) { return t[h.nextInt(t.length)]; }

    ItemStack piece(String matiere, String piece, int prot) { ItemStack i = o(Material.valueOf(matiere + "_" + piece)); return prot > 0 ? e(i, PROT, prot) : i; }

    // Les coffres d'un îlot au départ. libre : personne n'y est apparu, il paie le détour.
    List<ItemStack> ilot(boolean libre) {
        List<ItemStack> l = new ArrayList<>();
        l.add(chance(.5) ? o(Material.IRON_SWORD) : e(o(Material.STONE_SWORD), TRANCHANT, 1));
        // Deux pièces en fer, les deux autres plus légères.
        List<String> p = new ArrayList<>(List.of(PIECES));
        Collections.shuffle(p, h);
        for (int i = 0; i < 4; i++) l.add(piece(i < 2 ? "IRON" : un("CHAINMAIL", "CHAINMAIL", "GOLD", "LEATHER"), p.get(i), i >= 2 && chance(.6) ? 1 : 0));
        l.add(o(Material.WOOD, 64, h.nextInt(6))); l.add(o(un(Material.COBBLESTONE, Material.SANDSTONE), 32));
        l.add(o(Material.COOKED_BEEF, entre(6, 10)));
        l.add(o(Material.GOLDEN_APPLE, 2));
        l.add(e(o(Material.IRON_PICKAXE), EFFICACE, 2)); l.add(o(Material.STONE_AXE));
        switch (h.nextInt(4)) {
            case 0 -> l.add(o(Material.SNOW_BALL, 16));
            case 1 -> l.add(o(Material.EGG, 16));
            case 2 -> l.add(o(Material.FISHING_ROD));
            default -> { l.add(o(Material.BOW)); l.add(o(Material.ARROW, 12)); }
        }
        l.add(un(o(Material.WATER_BUCKET), o(Material.LAVA_BUCKET), o(Material.TNT, 3), potion(VITESSE2), potion(SOIN2)));
        if (libre) { l.add(o(Material.ENDER_PEARL)); l.add(rare()); }
        return l;
    }

    // Un îlot rempli à nouveau en cours de partie : de quoi repartir.
    List<ItemStack> regarni() { return new ArrayList<>(List.of(o(Material.WOOD, 48, h.nextInt(6)), o(Material.COOKED_BEEF, 5), o(Material.GOLDEN_APPLE), o(Material.ARROW, 10), rare(), rare())); }

    // Les coffres du galion.
    List<ItemStack> galion() {
        List<ItemStack> l = new ArrayList<>();
        l.add(o(Material.DIAMOND_SWORD)); l.add(e(o(Material.DIAMOND_SWORD), TRANCHANT, 1));
        for (String p : PIECES) l.add(piece("DIAMOND", p, h.nextInt(2)));
        for (int i = 0; i < 3; i++) l.add(o(Material.ENDER_PEARL, entre(1, 2)));
        l.add(e(o(Material.BOW), PUISSANCE, entre(1, 2))); l.add(o(Material.ARROW, 24));
        l.add(o(Material.GOLDEN_APPLE, 3)); l.add(o(Material.WOOD, 64, h.nextInt(6)));
        for (int i = 0; i < 12; i++) l.add(rare());
        if (chance(.35)) l.add(o(Material.GOLDEN_APPLE, 1, 1));
        return l;
    }

    ItemStack rare() {
        return switch (h.nextInt(14)) {
            case 0 -> e(o(Material.IRON_SWORD), TRANCHANT, 2);
            case 1 -> piece("DIAMOND", un(PIECES), 0);
            case 2, 3 -> piece("IRON", un(PIECES), 2);
            case 4 -> o(Material.ENDER_PEARL);
            case 5 -> o(Material.GOLDEN_APPLE, 2);
            case 6, 7 -> potion(SOIN2);
            case 8 -> potion(VITESSE2);
            case 9 -> potion(FEU_LONG);
            case 10 -> e(o(Material.STICK), RECUL, 2);
            case 11 -> o(Material.TNT, 4);
            case 12 -> o(un(Material.LAVA_BUCKET, Material.WATER_BUCKET));
            default -> o(un(Material.SNOW_BALL, Material.EGG), 16);
        };
    }

    // Partage ces objets entre ces coffres, dans des cases au hasard.
    void repartir(List<ItemStack> objets, List<Inventory> coffres) {
        Collections.shuffle(objets, h);
        for (Inventory i : coffres) i.clear();
        for (int n = 0; n < objets.size(); n++) {
            Inventory i = coffres.get(n % coffres.size());
            int s;
            do s = h.nextInt(i.getSize()); while (i.getItem(s) != null);
            i.setItem(s, objets.get(n));
        }
    }
}
