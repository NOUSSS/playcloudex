package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.List;
import org.bukkit.Color;
import org.bukkit.DyeColor;
import org.bukkit.Material;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.inventory.ItemStack;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;

// Un mode de jeu : ses règles et son équipement.
final class Mode {
    // Comment on gagne une manche (ou un point).
    enum But { ELIMINATION, COUPS, PONT, LITS, LIT_SAUT, VIES }

    // Les rayons du menu « Jouer », dans l'ordre, et la couleur de leur vitre.
    enum Famille {
        COMBAT("Combat", "§c", 14), ILES("Îles et lits", "§b", 3), FUN("Fun", "§e", 4);
        final String nom, couleur; final int vitre;
        Famille(String nom, String couleur, int vitre) { this.nom = nom; this.couleur = couleur; this.vitre = vitre; }
    }

    // Équipement pour une couleur d'équipe : 0-8 la barre, 9-35 le sac, 36-39 bottes, jambes, plastron, casque.
    interface Kit { ItemStack[] pour(DyeColor d); }

    final String id, nom, resume;
    final Carte.Type carte;
    final But but;
    final ItemStack icone;
    final Kit kit;
    String recul = "normal";
    int points = 1;                 // manches ou points pour gagner
    int coups;                      // COUPS : coups à donner, par joueur de l'équipe
    int vies;
    int invulnerable = 20;          // la moitié, en tics, entre deux coups
    boolean degats = true, chute = true, faim, regen = true, construire, figer, voirSante, remettre, recharge, jeter, fixe;   // recharge : la flèche revient ; jeter : même ses armes ; fixe : l'inventaire ne se range pas et ne se jette pas
    int reapparition;               // tics avant de revenir
    double perle = 16;              // secondes entre deux perles
    // Partie à plusieurs, par une salle d'attente et sans ELO : de min à max joueurs (max à 0 : pas une
    // partie), en « equipes » équipes au plus de parEquipe au plus (1 : chacun pour soi).
    int min = 2, max, parEquipe = 1, equipes = Integer.MAX_VALUE;
    Mode duo;                       // le même jeu par équipes de deux : dans le menu « Jouer », une façon d'y jouer et pas un jeu de plus
    boolean camarades;              // partie à plusieurs qu'un groupe peut aussi jouer en deux camps de n'importe quelle taille
    boolean clair;                  // vision nocturne pour tous, spectateurs compris : la lumière de la 1.8 n'entre pas sous un toit
    boolean frapper = true;         // faux : on ne peut pas se toucher
    long heure = -1;                // l'heure du ciel pendant la partie (18000 : minuit) ; -1 : celle du serveur
    boolean secret;                 // rôles cachés : pas de pseudo sur les têtes, les morts ne parlent qu'entre eux
    boolean sansBleu;               // pas de joueur bleu : ses blocs se confondraient avec l'eau
    int limite = 15;                // minutes avant l'égalité
    // Deux camps qui n'ont pas le même rôle : leurs noms, et comment les tirer au sort avec tous les joueurs.
    String[] camps;
    java.util.function.BiFunction<List<List<org.bukkit.entity.Player>>, java.util.Random, List<List<org.bukkit.entity.Player>>> roles;
    java.util.function.Function<Combat, Jeu> jeu = Jeu::new;
    final List<PotionEffect> effets = new ArrayList<>();
    final java.util.EnumSet<Material> cassables = java.util.EnumSet.noneOf(Material.class);

    Mode(String id, String nom, Carte.Type carte, But but, ItemStack icone, String resume, Kit kit) {
        this.id = id; this.nom = nom; this.carte = carte; this.but = but; this.icone = icone; this.resume = resume; this.kit = kit;
    }

    Mode effet(PotionEffectType t, int niveau) { effets.add(new PotionEffect(t, Integer.MAX_VALUE, niveau - 1, true, false)); return this; }

    // Se joue à chacun pour soi : pas les modes à deux camps (buts, lits).
    boolean seul() { return partie() ? parEquipe == 1 : but == But.ELIMINATION || but == But.COUPS || but == But.VIES; }

    boolean partie() { return max > 0; }

    // Se joue-t-il en combat libre ?
    boolean libre() { return carte == Carte.Type.ARENE || carte == Carte.Type.SUMO; }

    // Son rayon, d'après sa carte : un nouveau jeu sur une carte à lui va dans « Fun ».
    Famille famille() {
        return switch (carte) {
            case ARENE, BUILD, BOXE, SUMO -> Famille.COMBAT;
            case PONT, LITS, HIKA, BATON, PERLES, BEDWARS, SKYWARS -> Famille.ILES;
            default -> Famille.FUN;
        };
    }

    // On peut en jouer plusieurs manches (Menus.manches) : pas une course.
    boolean manches() { return !respawn() && but != But.COUPS && carte != Carte.Type.DEATHRUN && carte != Carte.Type.DROPPER; }

    static final int GROUPE = 16;   // joueurs au plus dans une partie « camarades »

    // Ces camps peuvent-ils y jouer ? Un défi ou un groupe ne passe pas par la salle d'attente.
    boolean accepte(List<? extends List<?>> camps) {
        return !partie() || camarades && camps.size() == 2 && camps.stream().mapToInt(List::size).sum() <= GROUPE || (!secret || camps.stream().mapToInt(List::size).sum() >= min) && camps.size() <= equipes && camps.stream().allMatch(c -> c.size() <= parEquipe) && camps.stream().mapToInt(List::size).sum() <= max;
    }

    // Se joue-t-il à deux camps de n'importe quelle taille, égaux ou non ?
    boolean camps() { return !partie() || camarades; }

    // Le rang de la couleur de l'équipe n, dans Combat.TEINTURES.
    int teinte(int n) { return sansBleu && n > 0 ? n + 1 : n; }

    boolean respawn() { return but == But.PONT || but == But.LITS || but == But.LIT_SAUT || but == But.VIES; }

    static final List<Mode> TOUS = new ArrayList<>();

    static Mode par(String id) { for (Mode m : TOUS) if (m.id.equalsIgnoreCase(id)) return m; return null; }

    static Mode ajouter(Mode m) { TOUS.add(m); return m; }

    // ---------- équipement ----------

    static final Enchantment TRANCHANT = Enchantment.DAMAGE_ALL, PROT = Enchantment.PROTECTION_ENVIRONMENTAL, SOLIDE = Enchantment.DURABILITY,
        FEU = Enchantment.FIRE_ASPECT, EFFICACE = Enchantment.DIG_SPEED, PROJ = Enchantment.PROTECTION_PROJECTILE, PUISSANCE = Enchantment.ARROW_DAMAGE,
        INFINI = Enchantment.ARROW_INFINITE, RECUL = Enchantment.KNOCKBACK;

    static ItemStack o(Material m) { return Texte.objet(m); }
    static ItemStack o(Material m, int n) { return Texte.objet(m, n, 0); }
    static ItemStack o(Material m, int n, int d) { return Texte.objet(m, n, d); }
    // e(objet, enchantement, niveau, …) : au-delà des niveaux normaux aussi.
    static ItemStack e(ItemStack i, Object... p) { for (int k = 0; k < p.length; k += 2) i.addUnsafeEnchantment((Enchantment) p[k], (Integer) p[k + 1]); return i; }
    static ItemStack inc(ItemStack i) { return Texte.incassable(i); }

    static ItemStack[] vide() { return new ItemStack[40]; }

    static void armure(ItemStack[] k, String matiere, Object... ench) {
        k[36] = e(o(Material.valueOf(matiere + "_BOOTS")), ench); k[37] = e(o(Material.valueOf(matiere + "_LEGGINGS")), ench);
        k[38] = e(o(Material.valueOf(matiere + "_CHESTPLATE")), ench); k[39] = e(o(Material.valueOf(matiere + "_HELMET")), ench);
    }

    static void armureSolide(ItemStack[] k) { for (int i = 36; i < 40; i++) if (k[i] != null) inc(k[i]); }

    static void cuir(ItemStack[] k, DyeColor d) {
        Color c = d.getColor();
        k[36] = Texte.cuir(Material.LEATHER_BOOTS, c); k[37] = Texte.cuir(Material.LEATHER_LEGGINGS, c); k[38] = Texte.cuir(Material.LEATHER_CHESTPLATE, c); k[39] = Texte.cuir(Material.LEATHER_HELMET, c);
    }

    static void remplir(ItemStack[] k, ItemStack i) { for (int s = 0; s < 36; s++) if (k[s] == null) k[s] = i.clone(); }

    static ItemStack potion(int data) { return o(Material.POTION, 1, data); }
    static final int SOIN2 = 16421, VITESSE2 = 8226, FEU_LONG = 8259, POISON = 16388, LENTEUR = 16394;

    static ItemStack teteOr(int n) { return Texte.nomme(o(Material.GOLDEN_APPLE, n), "§6Tête en or"); }

    static int donnee(DyeColor d) { return d.getWoolData(); }

    static {
        ajouter(new Mode("nodebuff", "NoDebuff", Carte.Type.ARENE, But.ELIMINATION, potion(SOIN2), "Potions de soin et perles", d -> {
            ItemStack[] k = vide(); armure(k, "DIAMOND", PROT, 2, SOLIDE, 3);
            k[0] = e(o(Material.DIAMOND_SWORD), TRANCHANT, 3, FEU, 2, SOLIDE, 3); k[1] = o(Material.ENDER_PEARL, 16); k[2] = potion(VITESSE2); k[3] = potion(FEU_LONG);
            k[8] = o(Material.GOLDEN_CARROT, 64); k[17] = potion(VITESSE2); k[26] = potion(VITESSE2); k[35] = potion(VITESSE2);
            remplir(k, potion(SOIN2)); return k;
        })).faim = true;
        ajouter(new Mode("debuff", "Debuff", Carte.Type.ARENE, But.ELIMINATION, potion(POISON), "NoDebuff avec poison et lenteur", d -> {
            ItemStack[] k = vide(); armure(k, "DIAMOND", PROT, 2, SOLIDE, 3);
            k[0] = e(o(Material.DIAMOND_SWORD), TRANCHANT, 3, FEU, 2, SOLIDE, 3); k[1] = o(Material.ENDER_PEARL, 16); k[2] = potion(VITESSE2); k[3] = potion(FEU_LONG);
            k[4] = potion(POISON); k[5] = potion(LENTEUR); k[8] = o(Material.GOLDEN_CARROT, 64); k[17] = potion(VITESSE2); k[26] = potion(VITESSE2); k[35] = potion(VITESSE2);
            k[13] = potion(POISON); k[14] = potion(LENTEUR); k[22] = potion(POISON); k[23] = potion(LENTEUR);
            remplir(k, potion(SOIN2)); return k;
        })).faim = true;
        Mode boxe = ajouter(new Mode("boxing", "Boxing", Carte.Type.BOXE, But.COUPS, o(Material.DIAMOND_CHESTPLATE), "Premier à 100 coups", d -> { ItemStack[] k = vide(); k[0] = inc(e(o(Material.DIAMOND_SWORD), TRANCHANT, 1)); return k; }));
        boxe.effet(PotionEffectType.SPEED, 2); boxe.degats = false; boxe.coups = 100; boxe.recul = "boxe";
        Mode sumo = ajouter(new Mode("sumo", "Sumo", Carte.Type.SUMO, But.ELIMINATION, o(Material.LEASH), "Pousse l'autre hors du ring", d -> vide()));
        sumo.degats = false; sumo.figer = true; sumo.points = 3; sumo.recul = "sumo";
        Mode gapple = ajouter(new Mode("gapple", "Gapple", Carte.Type.ARENE, But.ELIMINATION, o(Material.GOLDEN_APPLE, 1, 1), "Pommes de Notch, armure lourde", d -> {
            ItemStack[] k = vide(); armure(k, "DIAMOND", PROT, 4, SOLIDE, 3);
            k[0] = e(o(Material.DIAMOND_SWORD), TRANCHANT, 5, FEU, 2, SOLIDE, 3); k[1] = o(Material.GOLDEN_APPLE, 64, 1); k[2] = potion(8233); k[3] = potion(VITESSE2);
            k[11] = potion(8233); k[12] = potion(VITESSE2); k[20] = potion(8233); k[21] = potion(VITESSE2);
            for (int i = 0; i < 4; i++) k[14 + i] = k[36 + i].clone();
            return k;
        }));
        Mode combo = ajouter(new Mode("combo", "Combo", Carte.Type.ARENE, But.ELIMINATION, o(Material.RAW_FISH, 1, 3), "Aucun délai entre les coups", d -> {
            ItemStack[] k = vide(); armure(k, "DIAMOND", PROT, 4); armureSolide(k);
            k[0] = inc(e(o(Material.DIAMOND_SWORD), TRANCHANT, 3)); k[1] = o(Material.GOLDEN_APPLE, 64, 1); k[2] = o(Material.ENDER_PEARL, 16); return k;
        }));
        combo.effet(PotionEffectType.SPEED, 2); combo.invulnerable = 3; combo.recul = "combo";
        Mode uhc = ajouter(new Mode("builduhc", "BuildUHC", Carte.Type.BUILD, But.ELIMINATION, o(Material.LAVA_BUCKET), "Lave, eau, canne et arc", d -> {
            ItemStack[] k = vide(); armure(k, "DIAMOND", PROT, 2, SOLIDE, 1); k[37] = e(o(Material.DIAMOND_LEGGINGS), PROJ, 2, SOLIDE, 1); k[39] = e(o(Material.DIAMOND_HELMET), PROJ, 2, SOLIDE, 1);
            k[0] = e(o(Material.DIAMOND_SWORD), TRANCHANT, 3, SOLIDE, 3); k[1] = o(Material.FISHING_ROD); k[2] = e(o(Material.BOW), PUISSANCE, 3); k[3] = o(Material.GOLDEN_APPLE, 6); k[4] = teteOr(3);
            k[5] = o(Material.LAVA_BUCKET); k[6] = o(Material.WATER_BUCKET); k[7] = o(Material.COBBLESTONE, 64); k[8] = e(o(Material.DIAMOND_PICKAXE), EFFICACE, 3);
            k[9] = o(Material.ARROW, 32); k[32] = o(Material.LAVA_BUCKET); k[33] = o(Material.WATER_BUCKET); k[34] = o(Material.WOOD, 64); k[35] = e(o(Material.DIAMOND_AXE), EFFICACE, 3); return k;
        }));
        uhc.regen = false; uhc.construire = true; uhc.voirSante = true;
        Mode classique = ajouter(new Mode("classic", "Classic", Carte.Type.ARENE, But.ELIMINATION, o(Material.DIAMOND_SWORD), "Épée, canne et arc", d -> {
            ItemStack[] k = vide(); armure(k, "DIAMOND"); k[0] = o(Material.DIAMOND_SWORD); k[1] = o(Material.FISHING_ROD); k[2] = o(Material.BOW); k[3] = o(Material.GOLDEN_APPLE, 3); k[9] = o(Material.ARROW, 12); return k;
        }));
        classique.voirSante = true;
        Mode soupe = ajouter(new Mode("soup", "Soup", Carte.Type.ARENE, But.ELIMINATION, o(Material.MUSHROOM_SOUP), "Une soupe rend 3,5 cœurs", d -> {
            ItemStack[] k = vide(); armure(k, "IRON"); armureSolide(k); k[0] = inc(e(o(Material.DIAMOND_SWORD), TRANCHANT, 1)); remplir(k, o(Material.MUSHROOM_SOUP)); return k;
        }));
        soupe.effet(PotionEffectType.SPEED, 1);
        Mode hache = ajouter(new Mode("axe", "Axe", Carte.Type.ARENE, But.ELIMINATION, o(Material.IRON_AXE), "Hache en fer et potions", d -> {
            ItemStack[] k = vide(); armure(k, "IRON"); armureSolide(k); k[0] = inc(e(o(Material.IRON_AXE), TRANCHANT, 1)); k[1] = potion(VITESSE2); k[2] = o(Material.GOLDEN_APPLE, 3); for (int i = 3; i < 9; i++) k[i] = potion(SOIN2); k[27] = potion(VITESSE2); return k;
        }));
        Mode archer = ajouter(new Mode("archer", "Archer", Carte.Type.ARENE, But.ELIMINATION, o(Material.BOW), "Arc seulement", d -> {
            ItemStack[] k = vide(); cuir(k, d); for (int i = 36; i < 40; i++) e(k[i], PROT, 2); k[0] = inc(e(o(Material.BOW), PUISSANCE, 1, INFINI, 1)); k[1] = o(Material.GOLDEN_APPLE, 2); k[2] = o(Material.ENDER_PEARL, 2); k[9] = o(Material.ARROW, 1); return k;
        }));
        archer.effet(PotionEffectType.SPEED, 1); archer.voirSante = true;
        Mode pont = ajouter(new Mode("bridge", "Bridge", Carte.Type.PONT, But.PONT, o(Material.STAINED_CLAY, 1, 11), "Saute dans le but adverse, 5 points", d -> {
            ItemStack[] k = vide(); cuir(k, d); k[39] = null; k[0] = inc(o(Material.IRON_SWORD)); k[1] = inc(o(Material.BOW)); k[2] = inc(e(o(Material.DIAMOND_PICKAXE), EFFICACE, 2)); k[3] = o(Material.STAINED_CLAY, 64, donnee(d)); k[4] = o(Material.STAINED_CLAY, 64, donnee(d)); k[5] = o(Material.GOLDEN_APPLE, 8); k[8] = o(Material.ARROW, 1); return k;
        }));
        pont.points = 5; pont.construire = true; pont.figer = true; pont.chute = false; pont.recul = "pont"; pont.voirSante = true; pont.recharge = true; pont.cassables.add(Material.STAINED_CLAY);
        Mode lits = ajouter(new Mode("bedfight", "BedFight", Carte.Type.LITS, But.LITS, o(Material.BED), "Casse le lit, puis élimine", d -> { ItemStack[] k = litsBase(d); return k; }));
        lits.construire = true; lits.figer = true; lits.recul = "pont"; lits.reapparition = 60; lits.voirSante = true; lits.cassables.addAll(List.of(Material.WOOD, Material.WOOL, Material.BED_BLOCK));
        Mode boules = ajouter(new Mode("fireball", "Fireball Fight", Carte.Type.LITS, But.LITS, o(Material.FIREBALL), "BedFight avec boules de feu et TNT", d -> {
            ItemStack[] k = litsBase(d); k[5] = o(Material.FIREBALL, 6); k[6] = o(Material.TNT, 4); k[7] = o(Material.LADDER, 8); k[8] = o(Material.ENDER_STONE, 16); return k;
        }));
        boules.construire = true; boules.figer = true; boules.recul = "pont"; boules.reapparition = 60; boules.voirSante = true; boules.cassables.addAll(lits.cassables); boules.chute = false;
        // Le Hikabrain de Funcraft : barre, pommes et blocs vus dans des parties de 2017 ; les niveaux d'enchantement,
        // jamais publiés, sont ceux d'un autre serveur français.
        Mode hika = ajouter(new Mode("hikabrain", "Hikabrain", Carte.Type.HIKA, But.LIT_SAUT, o(Material.SANDSTONE, 1, 2), "Saute dans le lit adverse, 5 points", d -> {
            ItemStack[] k = vide(); cuir(k, d); for (int i : new int[] { 36, 37, 39 }) e(k[i], PROT, 2); armureSolide(k);
            k[0] = inc(e(o(Material.IRON_SWORD), TRANCHANT, 1)); k[1] = inc(e(o(Material.IRON_PICKAXE), EFFICACE, 1)); k[2] = o(Material.GOLDEN_APPLE, 64); for (int i = 3; i < 10; i++) k[i] = o(Material.SANDSTONE, 64, 2); return k;
        }));
        hika.points = 5; hika.construire = true; hika.figer = true; hika.chute = false; hika.recul = "pont"; hika.remettre = true; hika.voirSante = true; hika.cassables.add(Material.SANDSTONE);
        Mode baton = ajouter(new Mode("stickfight", "Stick Fight", Carte.Type.BATON, But.ELIMINATION, e(o(Material.STICK), RECUL, 1), "Bâton de recul, 5 manches", d -> {
            ItemStack[] k = vide(); k[0] = e(o(Material.STICK), RECUL, 1); k[1] = o(Material.WOOL, 64, donnee(d)); k[2] = inc(o(Material.SHEARS)); return k;
        }));
        baton.points = 5; baton.construire = true; baton.figer = true; baton.degats = false; baton.recul = "baton"; baton.remettre = true;
        Mode perles = ajouter(new Mode("pearlfight", "Pearl Fight", Carte.Type.PERLES, But.VIES, o(Material.ENDER_PEARL), "3 vies, perles et bâton de recul", d -> {
            ItemStack[] k = vide(); k[0] = e(o(Material.STICK), RECUL, 2); k[1] = o(Material.ENDER_PEARL, 16); k[2] = o(Material.WOOL, 32, donnee(d)); return k;
        }));
        perles.vies = 3; perles.construire = true; perles.figer = true; perles.degats = false; perles.recul = "baton"; perles.perle = 6; perles.reapparition = 20;
        Mode spleef = ajouter(new Mode("spleef", "Spleef", Carte.Type.SPLEEF, But.ELIMINATION, o(Material.DIAMOND_SPADE), "Creuse sous ses pieds", d -> { ItemStack[] k = vide(); k[0] = inc(e(o(Material.DIAMOND_SPADE), EFFICACE, 5)); return k; }));
        spleef.degats = false; spleef.figer = true; spleef.construire = true; spleef.points = 2; spleef.remettre = true; spleef.cassables.add(Material.SNOW_BLOCK);
        for (int n = 1; n <= 2; n++) {
            Mode bw = ajouter(new Mode(n == 1 ? "bedwars" : "bedwarsduo", n == 1 ? "Bedwars" : "Bedwars en équipes", Carte.Type.BEDWARS, But.LITS, o(Material.BED, n), "Protège ton lit, casse celui des autres", d -> { ItemStack[] k = vide(); cuir(k, d); k[0] = inc(o(Material.WOOD_SWORD)); return k; }));
            bw.min = n * 2; bw.max = n * 4; bw.parEquipe = n; bw.equipes = 4; bw.camarades = n == 2; bw.limite = 20; bw.jeu = Bedwars::new;
            bw.construire = true; bw.figer = true; bw.recul = "pont"; bw.reapparition = 100; bw.voirSante = true; bw.perle = 1;
            if (n == 2) par("bedwars").duo = bw;
        }
        Mode fragile = ajouter(new Mode("fragile", "Sol Fragile", Carte.Type.ETAGES, But.ELIMINATION, o(Material.WOOL, 1, 14), "Un bloc rouge cède sous tes pas", d -> vide()));
        fragile.max = 12; fragile.jeu = Etages::new; fragile.frapper = false; fragile.degats = false; fragile.chute = false; fragile.figer = true; fragile.remettre = true; fragile.clair = true;
        Mode course = ajouter(new Mode("deathrun", "Deathrun", Carte.Type.DEATHRUN, But.ELIMINATION, o(Material.FEATHER), "Le premier au bout, malgré les pièges", d -> vide()));
        course.max = 12; course.limite = 30; course.jeu = Deathrun::new; course.frapper = false; course.clair = true; course.fixe = true; course.degats = false; course.chute = false;
        Mode ciel = ajouter(new Mode("skywars", "Skywars", Carte.Type.SKYWARS, But.ELIMINATION, o(Material.CHEST), "Pille les coffres, reste le dernier", d -> vide()));
        ciel.max = 8; ciel.camarades = true; ciel.limite = 40; ciel.jeter = true; ciel.jeu = Skywars::new; ciel.construire = true; ciel.faim = true; ciel.voirSante = true; ciel.perle = 1;
        Mode props = ajouter(new Mode("prophunt", "Prop Hunt", Carte.Type.MANOIR, But.ELIMINATION, o(Material.BOOKSHELF), "Déguisé en meuble, ne te fais pas trouver", d -> vide()));
        props.min = 3; props.max = 12; props.parEquipe = 11; props.equipes = 2; props.camps = new String[] { "Chercheurs", "Cachés" }; props.roles = PropHunt::roles; props.jeu = PropHunt::new;
        props.chute = false; props.figer = true; props.fixe = true; props.reapparition = 60; props.heure = 18000;
        Mode murder = ajouter(new Mode("murder", "Murder", Carte.Type.MANOIR, But.ELIMINATION, o(Material.IRON_SWORD), "Un meurtrier se cache parmi vous", d -> vide()));
        murder.min = 4; murder.max = 16; murder.jeu = Murder::new; murder.secret = true; murder.fixe = true; murder.heure = 18000; murder.frapper = false; murder.chute = false; murder.figer = true;
        Mode de = ajouter(new Mode("deacoudre", "Dé à coudre", Carte.Type.BASSIN, But.VIES, o(Material.WATER_BUCKET), "Saute dans l'eau, évite les blocs", d -> { ItemStack[] k = vide(); cuir(k, d); return k; }));
        de.max = 10; de.sansBleu = true; de.vies = DeACoudre.VIES; de.limite = 30; de.jeu = DeACoudre::new; de.frapper = false; de.degats = false; de.chute = false;
        Mode tag = ajouter(new Mode("tnttag", "TNT Tag", Carte.Type.TAG, But.ELIMINATION, o(Material.TNT), "Refile la TNT avant qu'elle explose", d -> vide()));
        tag.min = 3; tag.max = 12; tag.limite = 40; tag.jeu = TntTag::new; tag.degats = false; tag.chute = false; tag.figer = true; tag.fixe = true;
        Mode puits = ajouter(new Mode("dropper", "Dropper", Carte.Type.DROPPER, But.ELIMINATION, o(Material.HOPPER), "Tombe jusqu'à l'eau sans rien toucher", d -> vide()));
        puits.max = 12; puits.limite = 10; puits.jeu = Dropper::new; puits.frapper = false; puits.figer = true; puits.fixe = true; puits.clair = true;
        Mode pixel = ajouter(new Mode("pixelparty", "Pixel Party", Carte.Type.BAL, But.ELIMINATION, o(Material.GOLD_RECORD), "Cours sur la bonne couleur, le reste tombe", d -> vide()));
        pixel.max = 16; pixel.limite = 40; pixel.jeu = PixelParty::new; pixel.frapper = false; pixel.degats = false; pixel.chute = false; pixel.figer = true; pixel.fixe = true; pixel.remettre = true; pixel.clair = true; pixel.heure = 18000; pixel.perle = 1;
    }

    static ItemStack[] litsBase(DyeColor d) {
        ItemStack[] k = vide(); cuir(k, d);
        k[0] = inc(o(Material.WOOD_SWORD)); k[1] = o(Material.WOOL, 64, donnee(d)); k[2] = inc(o(Material.SHEARS)); k[3] = inc(e(o(Material.WOOD_AXE), EFFICACE, 1)); k[4] = inc(e(o(Material.WOOD_PICKAXE), EFFICACE, 1)); k[9] = o(Material.WOOL, 64, donnee(d));
        return k;
    }
}
