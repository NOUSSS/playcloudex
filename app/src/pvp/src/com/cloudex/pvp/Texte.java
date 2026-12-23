package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import net.md_5.bungee.api.chat.BaseComponent;
import net.md_5.bungee.api.chat.ClickEvent;
import net.md_5.bungee.api.chat.HoverEvent;
import net.md_5.bungee.api.chat.TextComponent;
import org.bukkit.Color;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemFlag;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.ItemMeta;
import org.bukkit.inventory.meta.LeatherArmorMeta;
import org.bukkit.inventory.meta.SkullMeta;

// Textes, boutons du chat et objets.
final class Texte {
    static final String PREFIXE = "§b§lPVP §8» §f";
    static final String TITRE = "§b§lCLOUDEX §f§lPVP";

    static void dire(Player j, String t) { j.sendMessage(PREFIXE + t); }

    // Morceaux de chat : une String, ou un bouton fait par bouton().
    static void ligne(Player j, Object... morceaux) {
        TextComponent t = new TextComponent("");
        for (Object m : morceaux) {
            if (m instanceof BaseComponent b) t.addExtra(b);
            else for (BaseComponent b : TextComponent.fromLegacyText(String.valueOf(m))) t.addExtra(b);
        }
        j.spigot().sendMessage(t);
    }

    static BaseComponent bouton(String texte, String commande, String survol) {
        TextComponent t = new TextComponent(TextComponent.fromLegacyText(texte));
        t.setClickEvent(new ClickEvent(ClickEvent.Action.RUN_COMMAND, commande));
        if (survol != null) t.setHoverEvent(new HoverEvent(HoverEvent.Action.SHOW_TEXT, TextComponent.fromLegacyText(survol)));
        return t;
    }

    static void titre(Player j, String haut, String bas, int entree, int duree, int sortie) {
        j.showTitle(TextComponent.fromLegacyText(haut), TextComponent.fromLegacyText(bas), entree, duree, sortie);
    }

    static void barre(Player j, String t) {
        // Le sendActionBar de PandaSpigot n'envoie rien.
        ((org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer) j).getHandle().playerConnection.sendPacket(new net.minecraft.server.v1_8_R3.PacketPlayOutChat(new net.minecraft.server.v1_8_R3.ChatComponentText(t), (byte) 2));
    }

    static void son(Player j, Sound s, float volume, float hauteur) { j.playSound(j.getLocation(), s, volume, hauteur); }

    static String temps(long secondes) { return String.format("%02d:%02d", secondes / 60, secondes % 60); }

    static String dixieme(double x) { return String.format(Locale.FRANCE, "%.1f", x); }

    static String s(int n) { return n > 1 ? "s" : ""; }

    // ---------- objets ----------

    static ItemStack objet(Material m, int n, int data) { return new ItemStack(m, n, (short) data); }

    static ItemStack objet(Material m) { return new ItemStack(m); }

    static ItemStack nomme(ItemStack i, String nom, String... lignes) {
        ItemMeta m = i.getItemMeta();
        m.setDisplayName(nom);
        if (lignes.length > 0) {
            List<String> l = new ArrayList<>();
            for (String s : lignes) if (s != null) for (String x : s.split("\n")) l.add(x);
            m.setLore(l);
        }
        m.addItemFlags(ItemFlag.values());
        i.setItemMeta(m);
        return i;
    }

    // enchanter(objet, "tranchant", 3, …) : enchantements au-delà des niveaux normaux acceptés.
    static ItemStack enchanter(ItemStack i, Object... paires) {
        for (int k = 0; k < paires.length; k += 2) i.addUnsafeEnchantment((Enchantment) paires[k], (Integer) paires[k + 1]);
        return i;
    }

    static ItemStack incassable(ItemStack i) {
        ItemMeta m = i.getItemMeta();
        m.spigot().setUnbreakable(true);
        m.addItemFlags(ItemFlag.HIDE_UNBREAKABLE);
        i.setItemMeta(m);
        return i;
    }

    static ItemStack cuir(Material m, Color c) {
        ItemStack i = new ItemStack(m);
        LeatherArmorMeta meta = (LeatherArmorMeta) i.getItemMeta();
        meta.setColor(c);
        i.setItemMeta(meta);
        return incassable(i);
    }

    static ItemStack tete(String pseudo) {
        ItemStack i = new ItemStack(Material.SKULL_ITEM, 1, (short) 3);
        SkullMeta m = (SkullMeta) i.getItemMeta();
        m.setOwner(pseudo);
        i.setItemMeta(m);
        return i;
    }

    static ItemStack brillant(ItemStack i) {
        i.addUnsafeEnchantment(Enchantment.DURABILITY, 1);
        ItemMeta m = i.getItemMeta();
        m.addItemFlags(ItemFlag.values());
        i.setItemMeta(m);
        return i;
    }
}
