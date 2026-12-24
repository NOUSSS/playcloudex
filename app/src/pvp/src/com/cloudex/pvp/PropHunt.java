package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.function.BiConsumer;
import net.minecraft.server.v1_8_R3.BlockPosition;
import net.minecraft.server.v1_8_R3.IBlockData;
import net.minecraft.server.v1_8_R3.MovingObjectPosition;
import net.minecraft.server.v1_8_R3.Vec3D;
import net.minecraft.server.v1_8_R3.WorldServer;
import org.bukkit.Bukkit;
import org.bukkit.Color;
import org.bukkit.Effect;
import org.bukkit.FireworkEffect;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Firework;
import org.bukkit.entity.Player;
import org.bukkit.event.block.Action;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.FireworkMeta;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;
import org.bukkit.util.Vector;

// Prop Hunt : des joueurs déguisés en meubles, un chercheur (deux dès neuf joueurs). Trouvé, on cherche à son
// tour. Règles de serveurs connus : de The Hive, le choix entre cinq blocs, le vrai bloc quand on ne bouge plus,
// l'énergie du chercheur, les bruits, et ce qui arrive à trois minutes de la fin ; d'Hypixel, prendre l'apparence
// d'un meuble d'un clic droit, les trois coups et le cœur qui bat.
final class PropHunt extends Jeu {
    // Les réglages du mode, en secondes sauf mention contraire.
    static final int CACHETTE = 30, CHASSE = 300;       // pour se cacher, puis pour chercher
    static final int INDICE = 180;                      // avant la fin : les chercheurs apprennent les blocs qui restent, les cachés ont une épée
    static final int SPRINT = 30;                       // avant la fin : les chercheurs accélèrent
    static final int CHOIX = 5;                         // blocs proposés au départ
    static final int ECHANGE = 5, MIAOU = 5, FUSEE = 60;   // attente entre deux fois
    static final double DEGATS = 7, PORTEE = 4;         // trois coups pour trouver quelqu'un ; portée en blocs
    static final double COUT = 20, REPOS = 1.25;        // énergie sur 100 : un coup dans le vide, ce qui revient par tic
    static final double COEUR = 12;                     // blocs : le cœur du chercheur bat à cette distance
    static final int CAGE = 60;                         // hauteur, au-dessus du sol, où attend le chercheur

    // Les meubles possibles, tous dessinés pareil posés ou mobiles : ni coffre, ni lit, ni tête, ni pot garni.
    static final Map<Material, String> NOMS = new LinkedHashMap<>();
    private static final Map<Material, Material> OBJETS = Map.of(Material.CAULDRON, Material.CAULDRON_ITEM, Material.CAKE_BLOCK, Material.CAKE, Material.BREWING_STAND, Material.BREWING_STAND_ITEM);
    static {
        Object[] l = { Material.BOOKSHELF, "Bibliothèque", Material.WORKBENCH, "Établi", Material.FURNACE, "Four", Material.HAY_BLOCK, "Botte de paille", Material.PUMPKIN, "Citrouille", Material.JACK_O_LANTERN, "Citrouille-lanterne",
            Material.MELON_BLOCK, "Pastèque", Material.CAULDRON, "Chaudron", Material.ANVIL, "Enclume", Material.CAKE_BLOCK, "Gâteau", Material.TNT, "TNT", Material.NOTE_BLOCK, "Bloc musical", Material.JUKEBOX, "Juke-box",
            Material.LOG, "Bûche", Material.LOG_2, "Bûche", Material.DISPENSER, "Distributeur", Material.DROPPER, "Dropper", Material.BREWING_STAND, "Alambic", Material.HOPPER, "Entonnoir", Material.SPONGE, "Éponge",
            Material.GOLD_BLOCK, "Bloc d'or", Material.IRON_BLOCK, "Bloc de fer", Material.EMERALD_BLOCK, "Bloc d'émeraude", Material.LAPIS_BLOCK, "Bloc de lapis", Material.COAL_BLOCK, "Bloc de charbon", Material.WOOL, "Laine", Material.LEAVES, "Buisson", Material.LEAVES_2, "Buisson" };
        for (int i = 0; i < l.length; i += 2) NOMS.put((Material) l[i], (String) l[i + 1]);
    }

    private static final Map<Carte, List<IBlockData>> MEUBLES = new HashMap<>();
    private static final List<UUID> derniers = new ArrayList<>();       // les chercheurs de la partie d'avant

    final Combat.Equipe chercheurs = c.equipes.get(0), caches = c.equipes.get(1);
    final int nombre = caches.membres.size();
    private final Map<UUID, Deguisement> deguisements = new HashMap<>();
    private final Map<UUID, List<IBlockData>> choix = new HashMap<>();
    private final Map<UUID, Double> energies = new HashMap<>();
    private final Map<String, Integer> attentes = new HashMap<>();      // « uuid quoi » -> tic où c'est à nouveau possible
    private final List<Combat.Combattant> trouves = new ArrayList<>();
    private final Map<UUID, Integer> trouvailles = new HashMap<>();     // chercheur -> combien il en a trouvé
    private final Passages passages = new Passages(c);
    private Combat.Combattant trouve;       // celui qu'on vient de trouver, pas encore annoncé
    private int tics;

    PropHunt(Combat c) { super(c); }

    // Les rôles : au hasard, mais pas deux parties de suite chercheur si d'autres peuvent l'être.
    static List<List<Player>> roles(List<List<Player>> camps, java.util.Random hasard) {
        List<Player> l = new ArrayList<>(camps.stream().flatMap(List::stream).toList());
        Collections.shuffle(l, hasard);
        l.sort(java.util.Comparator.comparing(j -> derniers.contains(j.getUniqueId())));
        int n = l.size() > 8 ? 2 : 1;
        derniers.clear();
        for (Player j : l.subList(0, n)) derniers.add(j.getUniqueId());
        return List.of(new ArrayList<>(l.subList(0, n)), new ArrayList<>(l.subList(n, l.size())));
    }

    int seconde() { return tics / 20; }

    int reste() { return CACHETTE + CHASSE - seconde(); }

    boolean chasse() { return seconde() >= CACHETTE; }

    boolean cache(Combat.Combattant m) { return m.equipe == caches; }

    static int combine(Block b) { return b.getTypeId() | b.getData() << 12; }

    static IBlockData etat(int combine) { return net.minecraft.server.v1_8_R3.Block.getByCombinedId(combine); }

    static Material matiere(IBlockData b) { return Material.getMaterial(net.minecraft.server.v1_8_R3.Block.getId(b.getBlock())); }

    static String nom(IBlockData b) { return NOMS.getOrDefault(matiere(b), "Chaise"); }

    // Une chaise ne se choisit pas dans le menu, les marches des escaliers y passeraient aussi ; à l'envers, c'est du plafond.
    static boolean meuble(Block b) { return NOMS.containsKey(b.getType()) || b.getType().name().endsWith("_STAIRS") && b.getData() < 4; }

    static ItemStack objet(IBlockData b) {
        Material m = matiere(b);
        int d = m == Material.LOG || m == Material.LOG_2 || m == Material.LEAVES || m == Material.LEAVES_2 ? b.getBlock().toLegacyData(b) & 3 : m == Material.SPONGE || m == Material.WOOL ? b.getBlock().toLegacyData(b) : 0;
        return Texte.objet(OBJETS.getOrDefault(m, m), 1, d);
    }

    // Ce qui est posé au sol, à côté d'une case où l'on marche, au moins trois fois dans la carte : le reste se
    // verrait tout de suite. Le plus courant de chaque sorte (orientation, essence).
    static List<IBlockData> meubles(Terrain t) {
        return MEUBLES.computeIfAbsent(t.carte, k -> {
            Map<Material, Map<Integer, Integer>> n = new LinkedHashMap<>();
            java.util.Set<Block> vus = new java.util.HashSet<>();
            for (int[] p : t.carte.cachette.places) for (int d = 0; d < 4; d++) {
                Block b = t.monde.getBlockAt(t.ox + p[0] + Maison.DX[d], p[1], t.oz + p[2] + Maison.DZ[d]);
                if (!vus.add(b) || !NOMS.containsKey(b.getType()) || !b.getRelative(0, -1, 0).getType().isOccluding() || b.getRelative(0, 1, 0).getType().isOccluding()) continue;
                n.computeIfAbsent(b.getType(), q -> new HashMap<>()).merge(combine(b), 1, Integer::sum);
            }
            List<IBlockData> l = new ArrayList<>();
            for (Map<Integer, Integer> v : n.values()) if (v.values().stream().mapToInt(Integer::intValue).sum() >= 3) l.add(etat(Collections.max(v.entrySet(), Map.Entry.comparingByValue()).getKey()));
            return l;
        });
    }

    // ---------- départ ----------

    // Le chercheur attend très haut, aveuglé, sur un sol invisible ; il rejoint le manoir quand la chasse commence.
    @Override Location depart(Combat.Combattant m) {
        if (cache(m) || chasse()) return hall(m);
        for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) for (int y = 0; y <= 4; y++) if (y == 0 || y == 4 || Math.abs(x) == 2 || Math.abs(z) == 2)
            c.terrain.monde.getBlockAt(c.terrain.ox + x, Chantier.SOL + CAGE + y, c.terrain.oz + z).setTypeIdAndData(Material.BARRIER.getId(), (byte) 0, false);
        return new Location(c.terrain.monde, c.terrain.ox + .5, Chantier.SOL + CAGE + 1, c.terrain.oz + .5 + m.equipe.membres.indexOf(m), 0, 0);
    }

    // En rond au milieu du hall, tournés vers les portes.
    private Location hall(Combat.Combattant m) {
        double a = 2 * Math.PI * m.equipe.membres.indexOf(m) / Math.max(1, m.equipe.membres.size()), r = m.equipe.membres.size() > 1 ? 1.8 : 0;
        int[] h = c.terrain.carte.cachette.coeur;
        return new Location(c.terrain.monde, c.terrain.ox + h[0] + .5 + Math.cos(a) * r, h[1], c.terrain.oz + h[2] + .5 + Math.sin(a) * r, (float) Math.toDegrees(a) - 90, 0);
    }

    @Override void equiper(Combat.Combattant m, Player j) {
        if (!cache(m)) {
            if (!chasse()) { j.addPotionEffect(new PotionEffect(PotionEffectType.BLINDNESS, Integer.MAX_VALUE, 0, true, false), true); return; }
            armer(m, j);
            return;
        }
        List<IBlockData> l = new ArrayList<>(meubles(c.terrain));
        Collections.shuffle(l, c.pvp.hasard);
        l = l.isEmpty() ? List.of(etat(Material.BOOKSHELF.getId())) : l.subList(0, Math.min(CHOIX, l.size()));
        choix.put(m.id, l);
        Deguisement d = deguisements.remove(m.id);
        if (d != null) d.retirer(c.presents());
        deguisements.put(m.id, new Deguisement(j, l.get(0)));
        barre(m, j);
        choisir(j, m);
    }

    // Épée, cuir rouge : on reconnaît un chercheur de loin.
    private void armer(Combat.Combattant m, Player j) {
        ItemStack[] k = Mode.vide();
        Mode.cuir(k, m.equipe.teinture);
        j.getInventory().setArmorContents(java.util.Arrays.copyOfRange(k, 36, 40));
        j.getInventory().setItem(0, Texte.nomme(Texte.incassable(new ItemStack(Material.IRON_SWORD)), "§cFrappe les meubles suspects"));
        energies.put(m.id, 100.0);
        if (reste() <= SPRINT) courir(j);
    }

    private void barre(Combat.Combattant m, Player j) {
        Deguisement d = deguisements.get(m.id);
        j.getInventory().setItem(0, Texte.nomme(objet(d.bloc), "§b" + nom(d.bloc) + " §7(ton déguisement)", "§7Clic droit sur un meuble : le devenir"));
        j.getInventory().setItem(3, Texte.nomme(new ItemStack(Material.RAW_FISH), "§eMiauler §7(clic droit)"));
        j.getInventory().setItem(4, Texte.nomme(new ItemStack(Material.FIREWORK), "§eFeu d'artifice §7(clic droit)"));
        if (chasse() && reste() <= INDICE) j.getInventory().setItem(1, Texte.incassable(new ItemStack(Material.WOOD_SWORD)));
    }

    private void choisir(Player j, Combat.Combattant m) {
        Menus.Menu menu = new Menus.Menu("§8Ton déguisement", 3);
        List<IBlockData> l = choix.get(m.id);
        for (int i = 0; i < l.size(); i++) {
            IBlockData b = l.get(i);
            BiConsumer<Player, org.bukkit.event.inventory.ClickType> a = (p, k) -> { p.closeInventory(); if (deguisements.containsKey(m.id) && !chasse()) devenir(m, p, b); };
            menu.bouton(9 + (9 - l.size()) / 2 + i, Texte.nomme(objet(b), "§b" + nom(b)), a);
        }
        j.openInventory(menu.inv);
    }

    private void devenir(Combat.Combattant m, Player j, IBlockData b) {
        deguisements.get(m.id).changer(b, c.presents());
        barre(m, j);
        Texte.son(j, Sound.ITEM_PICKUP, .6f, 1.2f);
        Texte.barre(j, "§fTu es déguisé en §b" + nom(b));
    }

    @Override void commencer() {
        tics = 0;
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            if (j == null || !m.present) continue;
            if (cache(m)) Texte.titre(j, "§9Cache-toi", "§fImmobile, tu deviens un vrai bloc", 0, 60, 10); else Texte.titre(j, "§cTu cherches", "§fLes autres se cachent", 0, 60, 10);
        }
    }

    // ---------- pendant la partie ----------

    @Override void tic() {
        tics++;
        passages.tic();
        List<Player> presents = c.presents();
        for (Deguisement d : deguisements.values()) { d.tic(presents); if (tics % 10 == 0) etatDuBloc(d); }
        if (caches.membres.stream().noneMatch(m -> m.present && m.vivant)) { c.finir(chercheurs); return; }
        for (Combat.Combattant m : chercheurs.membres) if (m.present && m.vivant && m.joueur() != null && chasse()) chercher(m, m.joueur());
        if (tics % 20 != 0) return;
        int s = seconde();
        if (s < CACHETTE) {
            for (Combat.Combattant m : chercheurs.membres) if (m.joueur() != null && s > 3) Texte.titre(m.joueur(), "§c" + (CACHETTE - s), "§favant la chasse", 0, 25, 0);
            if (CACHETTE - s <= 3) c.son(Sound.NOTE_PLING, 1);
        }
        if (s == CACHETTE) lacher();
        if (reste() == INDICE) indice();
        if (reste() == SPRINT) {
            for (Combat.Combattant m : chercheurs.membres) if (m.joueur() != null && m.vivant) courir(m.joueur());
            c.annoncer(Texte.PREFIXE + "§cPlus que " + SPRINT + " s : §fles chercheurs courent plus vite.");
        }
        if (reste() <= 5 && reste() > 0) c.son(Sound.NOTE_PLING, 1);
        if (reste() <= 0) c.finir(caches);
    }

    private void etatDuBloc(Deguisement d) {
        if (d.pose != null) { Texte.barre(d.j, "§aTu es un vrai bloc"); return; }
        if (d.gene) { Texte.barre(d.j, "§cIl faut une case vide pour devenir un vrai bloc"); return; }
        // Il a bougé : le jeu garderait la phrase d'avant quelques secondes.
        if (d.immobile < 20) { if (d.dit) Texte.barre(d.j, ""); d.dit = false; return; }
        d.dit = true;
        Texte.barre(d.j, "§7Vrai bloc dans §f" + Math.max(1, (Deguisement.SOLIDE - d.immobile + 19) / 20) + " s");
    }

    private void lacher() {
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            if (j == null || !m.present || !m.vivant) continue;
            if (cache(m)) { j.closeInventory(); Texte.titre(j, "§cLa chasse commence", "§fNe bouge plus", 0, 40, 10); continue; }
            j.removePotionEffect(PotionEffectType.BLINDNESS);
            j.teleport(depart(m));
            armer(m, j);
            j.updateInventory();
            c.pvp.suivi(j);
            Texte.titre(j, "§cTrouve-les", "§f" + restants() + " joueur" + Texte.s(restants()) + " à trouver", 0, 40, 10);
        }
        c.montrer();
        c.son(Sound.WITHER_SPAWN, 1.4f);
    }

    private void indice() {
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            if (j == null || !m.present || !m.vivant) continue;
            Texte.son(j, Sound.LEVEL_UP, 1, 1);
            if (cache(m)) { barre(m, j); Texte.dire(j, "§eTu as une épée en bois §fpour repousser un chercheur."); } else Texte.dire(j, "§eLes blocs à trouver §fsont affichés à droite.");
        }
    }

    private static void courir(Player j) { j.addPotionEffect(new PotionEffect(PotionEffectType.SPEED, Integer.MAX_VALUE, 1, true, false), true); }

    private int restants() { return (int) caches.membres.stream().filter(m -> m.present && m.vivant).count(); }

    // L'énergie dans la barre d'expérience, et le cœur qui bat plus vite près d'un caché.
    private void chercher(Combat.Combattant m, Player j) {
        double e = Math.min(100, energies.getOrDefault(m.id, 100.0) + REPOS), pres = COEUR;
        energies.put(m.id, e);
        j.setExp((float) Math.min(.999, e / 100));
        for (Deguisement d : deguisements.values()) pres = Math.min(pres, d.j.getLocation().distance(j.getLocation()));
        if (pres < COEUR && libre(m, "coeur", 6 + (int) (pres * 2))) Texte.son(j, Sound.NOTE_BASS_DRUM, .8f, .6f);
    }

    // Vrai si c'est possible maintenant ; il faudra alors attendre « tics » avant la fois suivante.
    private boolean libre(Combat.Combattant m, String quoi, int tics) {
        if (attentes.getOrDefault(m.id + quoi, 0) > this.tics) return false;
        attentes.put(m.id + quoi, this.tics + tics);
        return true;
    }

    private void attendre(Combat.Combattant m, Player j, String quoi) { Texte.barre(j, "§cEncore §f" + ((attentes.get(m.id + quoi) - tics) / 20 + 1) + " s"); }

    // Un joueur caché n'existe pas pour le jeu des autres : c'est ici qu'on regarde ce que le coup a touché.
    @Override void bras(Combat.Combattant m, Player j) {
        if (cache(m) || !chasse() || attentes.getOrDefault(m.id + "bras", 0) > tics) return;
        double e = energies.getOrDefault(m.id, 100.0);
        if (e < COUT) { Texte.barre(j, "§cTu t'épuises : vise mieux"); return; }
        Location o = j.getEyeLocation();
        Vector v = o.getDirection().multiply(PORTEE);
        WorldServer w = Monde.nms(c.terrain.monde);
        Vec3D a = new Vec3D(o.getX(), o.getY(), o.getZ()), b = new Vec3D(o.getX() + v.getX(), o.getY() + v.getY(), o.getZ() + v.getZ());
        MovingObjectPosition mur = w.rayTrace(a, b, false, true, false);
        BlockPosition vise = mur == null ? null : mur.a();
        if (mur != null) b = mur.pos;
        for (Combat.Combattant x : caches.membres) {
            Deguisement d = deguisements.get(x.id);
            if (d == null || !x.vivant || !(d.pose != null ? d.pose.equals(vise) : d.touche(a, b))) continue;
            if (!Regles.franc(d.j)) return;
            d.reveiller(c.presents(), 60);
            Location l = d.j.getLocation().add(0, .5, 0);
            l.getWorld().playEffect(l, Effect.STEP_SOUND, combine(d));
            d.j.damage(DEGATS, j);
            if (cache(x)) Texte.barre(j, "§aTouché ! §f" + Texte.dixieme(d.j.getHealth() / 2) + " §c❤");
            Texte.son(j, Sound.SUCCESSFUL_HIT, .8f, 1);
            return;
        }
        energies.put(m.id, e - COUT);
    }

    private static int combine(Deguisement d) { return net.minecraft.server.v1_8_R3.Block.getCombinedId(d.bloc); }

    // Les cachés ne frappent qu'une fois armés.
    @Override boolean frappe(Combat.Combattant a, Combat.Combattant v) { return !cache(a) || a.joueur() != null && a.joueur().getItemInHand() != null && a.joueur().getItemInHand().getType() == Material.WOOD_SWORD; }

    @Override boolean clic(PlayerInteractEvent e, Combat.Combattant m) {
        e.setCancelled(true);
        // Un clic droit sur un établi ou une enclume donne aussi un coup de bras : ce n'est pas une attaque.
        if (e.getAction() == Action.RIGHT_CLICK_BLOCK) attentes.put(m.id + "bras", tics + 2);
        if (e.getAction() == Action.RIGHT_CLICK_BLOCK && passages.clic(e.getClickedBlock())) return true;
        if (!cache(m) || e.getAction() != Action.RIGHT_CLICK_BLOCK && e.getAction() != Action.RIGHT_CLICK_AIR) return true;
        Player j = e.getPlayer();
        Deguisement d = deguisements.get(m.id);
        // Le serveur va lui renvoyer les cases autour de son clic, donc peut-être le bloc où il est : il n'y est plus.
        if (d.pose != null) d.reveiller(c.presents(), 10);
        Material t = e.getItem() == null ? Material.AIR : e.getItem().getType();
        if (t == Material.RAW_FISH) {
            if (libre(m, "miaou", MIAOU * 20)) j.getWorld().playSound(j.getLocation(), Sound.CAT_MEOW, 1, 1); else attendre(m, j, "miaou");
        } else if (t == Material.FIREWORK) {
            if (libre(m, "fusee", FUSEE * 20)) fusee(j.getLocation()); else attendre(m, j, "fusee");
        } else if (e.getAction() == Action.RIGHT_CLICK_BLOCK && meuble(e.getClickedBlock())) {
            IBlockData b = etat(combine(e.getClickedBlock()));
            if (b == d.bloc) return true;
            if (libre(m, "echange", ECHANGE * 20)) devenir(m, j, b); else attendre(m, j, "echange");
        } else if (!chasse() && t != Material.AIR && t != Material.WOOD_SWORD) choisir(j, m);
        return true;
    }

    private void fusee(Location l) {
        Firework f = l.getWorld().spawn(l.add(0, 1, 0), Firework.class);
        FireworkMeta m = f.getFireworkMeta();
        m.addEffect(FireworkEffect.builder().with(FireworkEffect.Type.BALL).withColor(Color.AQUA, Color.WHITE).build());
        m.setPower(0);
        f.setFireworkMeta(m);
    }

    // ---------- trouvé ----------

    @Override boolean revient(Combat.Combattant m) { return true; }

    // Appelé juste après mort() : celui qu'on vient de trouver est déjà passé chez les chercheurs.
    @Override String recit(Combat.Combattant m, Combat.Combattant tueur) {
        String par = tueur == null ? "" : " par " + tueur.equipe.couleur + tueur.nom;
        if (m != trouve) return tueur == null ? null : " §7a été assommé" + par;
        trouve = null;
        int n = restants();
        return " §7a été trouvé" + par + (n > 0 ? " §8· §f" + n + " §7encore caché" + Texte.s(n) : "");
    }

    @Override void mort(Combat.Combattant m, Player j, Combat.Combattant tueur, boolean definitif) {
        if (!cache(m)) return;
        Deguisement d = deguisements.remove(m.id);
        if (d != null) d.retirer(c.presents());
        j.getWorld().playSound(j.getLocation(), Sound.HURT_FLESH, 1, 1);
        m.tenu = c.dureeManche();
        trouves.add(m);
        trouve = m;
        if (tueur != null) trouvailles.merge(tueur.id, 1, Integer::sum);
        passer(m, chercheurs);
        Texte.titre(j, "§cTrouvé", "§fTu cherches avec les autres", 0, 50, 10);
    }

    private static void passer(Combat.Combattant m, Combat.Equipe e) { m.equipe.membres.remove(m); m.equipe = e; e.membres.add(m); }

    // Parti en se cachant : il n'a pas tenu jusqu'au bout.
    @Override boolean partir(Combat.Combattant m, Player j) {
        Deguisement d = deguisements.remove(m.id);
        if (d != null) d.retirer(c.presents());
        if (cache(m) && c.etat == Combat.Etat.COURS) trouves.add(m);
        return false;
    }

    @Override String fin() { return c.gagnante == null ? null : c.gagnante == chercheurs ? "§cTout le monde a été trouvé" : "§f" + restants() + " §9joueur" + (restants() > 1 ? "s n'ont" : " n'a") + " pas été trouvé" + Texte.s(restants()); }

    @Override String bilan(Combat.Combattant m) { return null; }

    @Override String place(Combat.Combattant m) {
        if (trouves.contains(m)) return "Trouvé au bout de §f" + Texte.temps(Math.max(0, m.tenu));
        return cache(m) ? "Personne ne t'a trouvé" : "Joueurs trouvés §f" + trouvailles.getOrDefault(m.id, 0);
    }

    // Ceux qu'on a trouvés n'ont pas gagné, même si les chercheurs l'emportent : ils ont leur propre camp au bilan.
    @Override void finir() {
        demasquer();
        for (Player j : c.presents()) { j.removePotionEffect(PotionEffectType.BLINDNESS); j.setExp(0); }
        if (trouves.isEmpty()) return;
        Combat.Equipe t = new Combat.Equipe(2, "Trouvés", org.bukkit.ChatColor.GRAY, org.bukkit.DyeColor.SILVER);
        for (Combat.Combattant m : trouves) passer(m, t);
        c.equipes.add(t);
        c.equipes.removeIf(e -> e.membres.isEmpty());
        for (Combat.Equipe e : c.equipes) e.rang = e == c.gagnante ? 1 : e == t ? c.equipes.size() : 2;
    }

    private void demasquer() { for (Deguisement d : deguisements.values()) d.retirer(c.presents()); deguisements.clear(); }

    @Override void fermer() { demasquer(); }

    @Override void tempsEcoule() { c.finir(caches); }

    // Pas un caché, ça le trahirait ; ni le chercheur tant qu'il attend, aveuglé, au-dessus du manoir.
    @Override boolean suivable(Combat.Combattant m) { return !cache(m) && chasse(); }

    // ---------- tableau ----------

    @Override List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        l.add(chasse() ? "§7Fin dans §f" + Texte.temps(Math.max(0, reste())) : "§7Chasse dans §f" + Texte.temps(CACHETTE - seconde()));
        l.add("§7Cachés §f" + restants() + "§7/" + nombre);
        if (m == null) return l;
        l.add("");
        Deguisement d = deguisements.get(m.id);
        if (d != null) { l.add("§9Tu te caches"); l.add("§f" + nom(d.bloc)); return l; }
        l.add("§cTu cherches");
        l.add("§7Trouvés §f" + trouvailles.getOrDefault(m.id, 0));
        if (!chasse() || reste() > INDICE) return l;
        Map<String, Integer> n = new java.util.TreeMap<>();
        for (Deguisement x : deguisements.values()) n.merge(nom(x.bloc), 1, Integer::sum);
        l.add(" ");
        for (var e : n.entrySet()) if (l.size() < 10) l.add("§e" + e.getKey() + (e.getValue() > 1 ? " §f×" + e.getValue() : ""));
        return l;
    }
}
