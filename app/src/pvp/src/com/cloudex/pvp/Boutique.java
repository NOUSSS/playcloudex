package com.cloudex.pvp;

import com.cloudex.pvp.Bedwars.Camp;
import com.cloudex.pvp.Bedwars.Fourbi;
import com.cloudex.pvp.Bedwars.Monnaie;
import com.cloudex.pvp.Bedwars.Piege;
import java.util.ArrayList;
import java.util.List;
import java.util.function.Function;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.PotionMeta;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;

// Ce qu'on achète en Bedwars : les articles et leurs prix, puis les améliorations de l'équipe.
final class Boutique {
    // Un cran d'outil ; l'objet est neuf à chaque appel.
    record Cran(Material m, int efficacite, Monnaie monnaie, int prix, String nom) {
        ItemStack objet() { ItemStack i = Mode.inc(new ItemStack(m)); i.addUnsafeEnchantment(Enchantment.DIG_SPEED, efficacite); return i; }
    }

    static final List<Cran> PIOCHES = List.of(new Cran(Material.WOOD_PICKAXE, 1, Monnaie.FER, 10, "Pioche en bois"), new Cran(Material.IRON_PICKAXE, 2, Monnaie.FER, 10, "Pioche en fer"), new Cran(Material.GOLD_PICKAXE, 3, Monnaie.OR, 3, "Pioche en or"), new Cran(Material.DIAMOND_PICKAXE, 3, Monnaie.OR, 6, "Pioche en diamant"));
    static final List<Cran> HACHES = List.of(new Cran(Material.WOOD_AXE, 1, Monnaie.FER, 10, "Hache en bois"), new Cran(Material.STONE_AXE, 1, Monnaie.FER, 10, "Hache en pierre"), new Cran(Material.IRON_AXE, 2, Monnaie.OR, 3, "Hache en fer"), new Cran(Material.DIAMOND_AXE, 3, Monnaie.OR, 6, "Hache en diamant"));

    // Le joueur qui achète.
    record Client(Bedwars b, Combat.Combattant m, Player j) { Camp camp() { return b.camp(m); } Fourbi fourbi() { return b.fourbi(m); } }

    // refus : pourquoi il ne peut pas l'avoir (null : il peut) ; donner : fait une fois payé.
    static final class Article {
        final String nom, resume; final Monnaie monnaie; final int prix;
        final Function<Client, ItemStack> objet;
        Function<Client, String> refus = c -> null;
        java.util.function.BiConsumer<Client, ItemStack> donner;
        Article(String nom, String resume, Monnaie m, int prix, Function<Client, ItemStack> objet) { this.nom = nom; this.resume = resume; monnaie = m; this.prix = prix; this.objet = objet; }
    }

    record Rayon(String nom, Material icone, List<Function<Client, Article>> articles) { }

    static final List<Rayon> RAYONS = new ArrayList<>();

    static Function<Client, Article> simple(String nom, String resume, Monnaie m, int prix, Function<Client, ItemStack> o) { Article a = new Article(nom, resume, m, prix, o); return c -> a; }

    static Function<Client, Article> simple(String nom, String resume, Monnaie m, int prix, Material o, int n) { return simple(nom, resume, m, prix, c -> new ItemStack(o, n)); }

    static Function<Client, Article> teint(String nom, String resume, Monnaie m, int prix, Material o, int n) { return simple(nom, resume, m, prix, c -> new ItemStack(o, n, c.m.equipe.teinture.getWoolData())); }

    static final List<Material> EPEES = List.of(Material.WOOD_SWORD, Material.STONE_SWORD, Material.IRON_SWORD, Material.DIAMOND_SWORD);

    static Function<Client, Article> epee(String nom, Monnaie m, int prix, Material t) {
        Article a = new Article(nom, null, m, prix, c -> Bedwars.epee(c.camp(), t));
        a.refus = c -> { for (ItemStack i : c.j.getInventory().getContents()) if (i != null && EPEES.indexOf(i.getType()) >= EPEES.indexOf(t)) return "Tu en as déjà une aussi bonne"; return null; };
        // Elle prend la place de la moins bonne qu'on avait.
        a.donner = (c, i) -> {
            for (Material x : EPEES) { int s = c.j.getInventory().first(x); if (s >= 0) { c.j.getInventory().setItem(s, i); return; } }
            donner(c.j, i);
        };
        return c -> a;
    }

    static Function<Client, Article> armure(String nom, Monnaie m, int prix, int niveau) {
        Article a = new Article(nom, "Jambières et bottes, gardées après la mort", m, prix, c -> new ItemStack(Material.valueOf(Bedwars.ARMURES[niveau] + "_BOOTS")));
        a.refus = c -> c.fourbi().armure >= niveau ? "Tu l'as déjà" : null;
        a.donner = (c, i) -> { c.fourbi().armure = niveau; c.b.armure(c.m, c.j); };
        return c -> a;
    }

    // Le cran suivant de la pioche ou de la hache ; le dernier, une fois tout acheté.
    static Function<Client, Article> outil(List<Cran> crans, boolean pioche) {
        return c -> {
            int n = pioche ? c.fourbi().pioche : c.fourbi().hache;
            Cran k = crans.get(Math.min(n, crans.size() - 1));
            Article a = new Article(k.nom, "Perd un cran à chaque mort", k.monnaie, k.prix, x -> k.objet());
            a.refus = x -> n >= crans.size() ? "Tu as la meilleure" : null;
            a.donner = (x, i) -> {
                int s = n == 0 ? -1 : x.j.getInventory().first(crans.get(n - 1).m);
                if (s >= 0) x.j.getInventory().setItem(s, i); else donner(x.j, i);
                if (pioche) x.fourbi().pioche++; else x.fourbi().hache++;
            };
            return a;
        };
    }

    static Function<Client, Article> potion(String nom, String resume, int prix, int data, PotionEffectType t, int secondes, int niveau) {
        return simple(nom, resume, Monnaie.EMERAUDE, prix, c -> {
            ItemStack i = new ItemStack(Material.POTION, 1, (short) data);
            PotionMeta m = (PotionMeta) i.getItemMeta();
            m.addCustomEffect(new PotionEffect(t, secondes * 20, niveau - 1), true);
            m.setDisplayName("§f" + nom);
            i.setItemMeta(m);
            return i;
        });
    }

    static {
        var laine = teint("Laine", null, Monnaie.FER, 4, Material.WOOL, 16);
        var argile = teint("Argile", "Tient à la boule de feu", Monnaie.FER, 12, Material.STAINED_CLAY, 16);
        var verre = teint("Verre", "Tient à la TNT", Monnaie.FER, 12, Material.STAINED_GLASS, 4);
        var fin = simple("Pierre de l'End", "Tient à la boule de feu", Monnaie.FER, 24, Material.ENDER_STONE, 12);
        var bois = simple("Planches", null, Monnaie.OR, 4, Material.WOOD, 16);
        var echelle = simple("Échelles", null, Monnaie.FER, 4, Material.LADDER, 8);
        var obsidienne = simple("Obsidienne", "Pioche en diamant seulement", Monnaie.EMERAUDE, 4, Material.OBSIDIAN, 4);
        var pierre = epee("Épée en pierre", Monnaie.FER, 10, Material.STONE_SWORD);
        var fer = epee("Épée en fer", Monnaie.OR, 7, Material.IRON_SWORD);
        var diamant = epee("Épée en diamant", Monnaie.EMERAUDE, 3, Material.DIAMOND_SWORD);
        var baton = simple("Bâton de recul", null, Monnaie.OR, 5, c -> Mode.e(new ItemStack(Material.STICK), Enchantment.KNOCKBACK, 1));
        var mailles = armure("Armure de mailles", Monnaie.FER, 30, 1);
        var plates = armure("Armure en fer", Monnaie.OR, 12, 2);
        var lourde = armure("Armure en diamant", Monnaie.EMERAUDE, 6, 3);
        Article ciseaux = new Article("Cisailles", "Gardées après la mort", Monnaie.FER, 20, c -> Mode.inc(new ItemStack(Material.SHEARS)));
        ciseaux.refus = c -> c.fourbi().cisailles ? "Tu les as déjà" : null;
        ciseaux.donner = (c, i) -> { c.fourbi().cisailles = true; donner(c.j, i); };
        Function<Client, Article> cisailles = c -> ciseaux;
        var pioche = outil(PIOCHES, true);
        var hache = outil(HACHES, false);
        var fleches = simple("Flèches", null, Monnaie.OR, 2, Material.ARROW, 8);
        var arc = simple("Arc", null, Monnaie.OR, 12, c -> Mode.inc(new ItemStack(Material.BOW)));
        var arcFort = simple("Arc puissant", null, Monnaie.OR, 20, c -> Mode.e(Mode.inc(new ItemStack(Material.BOW)), Enchantment.ARROW_DAMAGE, 1));
        var arcRecul = simple("Arc de recul", null, Monnaie.EMERAUDE, 5, c -> Mode.e(Mode.inc(new ItemStack(Material.BOW)), Enchantment.ARROW_DAMAGE, 1, Enchantment.ARROW_KNOCKBACK, 1));
        var vitesse = potion("Potion de vitesse", "Vitesse II, 45 s", 1, 8194, PotionEffectType.SPEED, 45, 2);
        var saut = potion("Potion de saut", "Saut V, 45 s", 1, 8203, PotionEffectType.JUMP, 45, 5);
        var invisible = potion("Potion d'invisibilité", "30 s, armure cachée, jusqu'au premier coup reçu", 2, 8206, PotionEffectType.INVISIBILITY, 30, 1);
        var pomme = simple("Pomme d'or", null, Monnaie.OR, 3, Material.GOLDEN_APPLE, 1);
        var boule = simple("Boule de feu", "Clic droit : la lancer", Monnaie.FER, 40, Material.FIREBALL, 1);
        var tnt = simple("TNT", "S'allume dès qu'on la pose", Monnaie.OR, 4, Material.TNT, 1);
        var perle = simple("Perle", null, Monnaie.EMERAUDE, 4, Material.ENDER_PEARL, 1);
        var oeuf = simple("Œuf-pont", "Laisse un pont de laine derrière lui", Monnaie.EMERAUDE, 1, Material.EGG, 1);
        var eau = simple("Seau d'eau", null, Monnaie.OR, 3, Material.WATER_BUCKET, 1);
        RAYONS.add(new Rayon("Le plus utile", Material.NETHER_STAR, List.of(laine, bois, pierre, mailles, pioche, cisailles, fleches, fin, argile, fer, plates, hache, pomme, arc, boule, tnt, diamant, lourde, oeuf, perle, invisible)));
        RAYONS.add(new Rayon("Blocs", Material.STAINED_CLAY, List.of(laine, argile, verre, fin, bois, echelle, obsidienne)));
        RAYONS.add(new Rayon("Épées", Material.GOLD_SWORD, List.of(pierre, fer, diamant, baton)));
        RAYONS.add(new Rayon("Armures", Material.CHAINMAIL_BOOTS, List.of(mailles, plates, lourde)));
        RAYONS.add(new Rayon("Outils", Material.STONE_PICKAXE, List.of(cisailles, pioche, hache)));
        RAYONS.add(new Rayon("Arcs", Material.BOW, List.of(fleches, arc, arcFort, arcRecul)));
        RAYONS.add(new Rayon("Potions", Material.BREWING_STAND_ITEM, List.of(vitesse, saut, invisible)));
        RAYONS.add(new Rayon("Divers", Material.TNT, List.of(pomme, boule, tnt, oeuf, perle, eau)));
    }

    // ---------- la boutique ----------

    static void ouvrir(Bedwars b, Combat.Combattant m, Player j) {
        Menus.Menu f = new Menus.Menu("§8Boutique", 6);
        rayon(f, new Client(b, m, j), 0);
        j.openInventory(f.inv);
    }

    static ItemStack vitre(int couleur) { return Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, 1, (short) couleur), "§r"); }

    static void rayon(Menus.Menu f, Client c, int n) {
        f.inv.clear(); f.actions.clear();
        for (int i = 0; i < RAYONS.size(); i++) {
            Rayon r = RAYONS.get(i);
            int k = i;
            f.bouton(i, Texte.nomme(new ItemStack(r.icone, 1, (short) (r.icone == Material.STAINED_CLAY ? c.m.equipe.teinture.getWoolData() : 0)), (i == n ? "§a§l" : "§f") + r.nom), (p, x) -> rayon(f, c, k));
        }
        for (int i = 0; i < 9; i++) f.inv.setItem(9 + i, vitre(i == n ? 5 : 7));
        List<Function<Client, Article>> l = RAYONS.get(n).articles;
        for (int i = 0; i < l.size(); i++) {
            Function<Client, Article> q = l.get(i);
            f.bouton(19 + i / 7 * 9 + i % 7, etiquette(c, q.apply(c)), (p, x) -> { if (acheter(c, q.apply(c))) rayon(f, c, n); });
        }
    }

    static ItemStack etiquette(Client c, Article a) {
        ItemStack i = a.objet.apply(c);
        String refus = a.refus.apply(c);
        int n = Bedwars.compte(c.j, a.monnaie);
        return Texte.nomme(i, (refus != null ? "§7" : n >= a.prix ? "§a" : "§c") + a.nom + (i.getAmount() > 1 ? " §7x" + i.getAmount() : ""), a.monnaie.compte(a.prix), a.resume == null ? null : "§7" + a.resume, refus != null ? "§8" + refus : n < a.prix ? "§cIl t'en manque " + (a.prix - n) : null);
    }

    static boolean acheter(Client c, Article a) {
        if (c.b.ici(c.j) != c.m) { c.j.closeInventory(); return false; }
        String refus = a.refus.apply(c);
        int n = Bedwars.compte(c.j, a.monnaie);
        if (refus != null || n < a.prix) return non(c.j, refus != null ? refus : "Il te manque " + a.monnaie.compte(a.prix - n));
        ItemStack i = a.objet.apply(c);
        if (a.donner == null && !tient(c.j, i)) return non(c.j, "Ton inventaire est plein");
        Bedwars.payer(c.j, a.monnaie, a.prix);
        if (a.donner != null) a.donner.accept(c, i); else donner(c.j, i);
        c.j.updateInventory();
        Texte.barre(c.j, "§a" + a.nom);
        Texte.son(c.j, Sound.NOTE_PLING, .6f, 1.8f);
        return true;
    }

    // Ce qui ne tient pas tombe aux pieds.
    static void donner(Player j, ItemStack i) { j.getInventory().addItem(i).values().forEach(r -> j.getWorld().dropItem(j.getLocation(), r)); }

    // Une case libre ou un tas à finir.
    static boolean tient(Player j, ItemStack i) {
        if (j.getInventory().firstEmpty() >= 0) return true;
        int place = 0;
        for (ItemStack x : j.getInventory().getContents()) if (x != null && x.isSimilar(i)) place += x.getMaxStackSize() - x.getAmount();
        return place >= i.getAmount();
    }

    static boolean non(Player j, String pourquoi) { Texte.barre(j, "§c" + pourquoi); Texte.son(j, Sound.ENDERMAN_TELEPORT, .5f, .5f); return false; }

    // ---------- améliorations de l'équipe ----------

    static final int[] PROTECTION = { 2, 4, 8, 16 }, HATE = { 2, 4 }, FORGE = { 2, 4, 6, 8 };
    static final String[] FORGES = { "Une fois et demie plus de fer et d'or", "Deux fois plus de fer et d'or", "Fait aussi des émeraudes", "Trois fois plus de fer et d'or" };

    static void ameliorations(Bedwars b, Combat.Combattant m, Player j) {
        Menus.Menu f = new Menus.Menu("§8Améliorations", 5);
        equipe(f, new Client(b, m, j));
        j.openInventory(f.inv);
    }

    static void equipe(Menus.Menu f, Client c) {
        f.inv.clear(); f.actions.clear();
        Camp k = c.camp();
        offre(f, c, 11, Material.IRON_SWORD, "Lames affûtées", "Tranchant I sur les épées", k.tranchant ? 1 : 0, new int[] { 4 }, () -> k.tranchant = true);
        offre(f, c, 12, Material.IRON_CHESTPLATE, "Protection", "Sur toute l'armure", k.protection, PROTECTION, () -> k.protection++);
        offre(f, c, 13, Material.GOLD_PICKAXE, "Mineur acharné", "Casse les blocs plus vite", k.hate, HATE, () -> k.hate++);
        offre(f, c, 14, Material.FURNACE, "Forge", FORGES[Math.min(k.forge, 3)], k.forge, FORGE, () -> k.forge++);
        offre(f, c, 15, Material.BEACON, "Source de soin", "Régénère les tiens sur l'île", k.soin ? 1 : 0, new int[] { 1 }, () -> k.soin = true);
        for (int i = 0; i < 9; i++) f.inv.setItem(18 + i, vitre(7));
        int n = k.pieges.size(), prix = 1 << n;
        for (Piege p : Piege.values()) {
            boolean plein = n >= 3;
            f.bouton(28 + p.ordinal(), Texte.nomme(new ItemStack(p.icone), (plein ? "§7" : Bedwars.compte(c.j, Monnaie.DIAMANT) >= prix ? "§a" : "§c") + p.nom, plein ? null : Monnaie.DIAMANT.compte(prix), "§7" + p.resume, plein ? "§8Trois pièges au plus" : null), (q, x) -> {
                if (c.b.ici(q) != c.m) { q.closeInventory(); return; }
                if (k.pieges.size() >= 3) { non(q, "Trois pièges au plus"); return; }
                if (depenser(c, 1 << k.pieges.size(), "le piège " + p.nom)) { k.pieges.add(p); equipe(f, c); }
            });
        }
        // Les pièges posés, dans l'ordre où ils serviront.
        for (int i = 0; i < 3; i++) f.inv.setItem(32 + i, i < n ? Texte.nomme(new ItemStack(k.pieges.get(i).icone, i + 1), "§fPiège " + (i + 1) + " : §b" + k.pieges.get(i).nom) : Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, i + 1, (short) 8), "§7Piège " + (i + 1) + " : aucun"));
    }

    static void offre(Menus.Menu f, Client c, int s, Material icone, String nom, String resume, int niveau, int[] prix, Runnable fait) {
        boolean fini = niveau >= prix.length;
        String t = nom + (prix.length > 1 ? " " + new String[] { "I", "II", "III", "IV" }[Math.min(niveau, prix.length - 1)] : "");
        f.bouton(s, Texte.nomme(new ItemStack(icone, Math.max(1, niveau)), (fini ? "§7" : Bedwars.compte(c.j, Monnaie.DIAMANT) >= prix[niveau] ? "§a" : "§c") + t, fini ? null : Monnaie.DIAMANT.compte(prix[niveau]), "§7" + resume, fini ? "§8Déjà au plus haut" : null), (q, x) -> {
            if (c.b.ici(q) != c.m) { q.closeInventory(); return; }
            if (fini) { non(q, "Déjà au plus haut"); return; }
            // Un coéquipier a pu l'acheter pendant que ce menu était ouvert.
            if (niveau(c.camp(), icone) != niveau) { equipe(f, c); return; }
            if (!depenser(c, prix[niveau], t)) return;
            fait.run();
            c.b.appliquer(c.camp());
            equipe(f, c);
        });
    }

    static int niveau(Camp k, Material icone) { return switch (icone) { case IRON_SWORD -> k.tranchant ? 1 : 0; case IRON_CHESTPLATE -> k.protection; case GOLD_PICKAXE -> k.hate; case FURNACE -> k.forge; default -> k.soin ? 1 : 0; }; }

    static boolean depenser(Client c, int prix, String quoi) {
        int n = Bedwars.compte(c.j, Monnaie.DIAMANT);
        if (n < prix) return non(c.j, "Il te manque " + Monnaie.DIAMANT.compte(prix - n));
        Bedwars.payer(c.j, Monnaie.DIAMANT, prix);
        c.j.updateInventory();
        for (Combat.Combattant m : c.m.equipe.membres) { Player j = m.joueur(); if (m.present && j != null) { Texte.dire(j, m == c.m ? "Acheté : §b" + quoi : c.m.equipe.couleur + c.m.nom + " §7a acheté §b" + quoi); Texte.son(j, Sound.NOTE_PLING, .6f, 1.8f); } }
        return true;
    }
}
