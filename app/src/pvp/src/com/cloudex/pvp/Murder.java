package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import org.bukkit.Effect;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.ArmorStand;
import org.bukkit.entity.Arrow;
import org.bukkit.entity.Item;
import org.bukkit.entity.Player;
import org.bukkit.event.Event;
import org.bukkit.event.block.Action;
import org.bukkit.event.entity.EntityDamageByEntityEvent;
import org.bukkit.event.entity.EntityDamageEvent;
import org.bukkit.event.player.PlayerDropItemEvent;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.event.player.PlayerPickupItemEvent;
import org.bukkit.inventory.ItemStack;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;
import org.bukkit.util.EulerAngle;
import org.bukkit.util.Vector;

// Le Murder Mystery d'Hypixel, en classique : un meurtrier et son couteau (qu'il peut lancer), un détective et son
// arc, des innocents. Tout tue d'un coup. Dix lingots ramassés donnent un arc et une flèche ; tirer sur un innocent
// fait mourir aussi le tireur ; l'arc du détective tombé par terre se reprend. Au bout du temps, les innocents gagnent.
// Pendant la partie chacun est seul dans son équipe, pour que rien ne trahisse les rôles : les deux camps ne sont
// faits qu'à la fin (gagner).
final class Murder extends Jeu {
    // Les réglages du mode, en tics (20 par seconde).
    static final int DUREE = 300 * 20, ARMES = 10 * 20;       // la partie ; ce qu'attendent les armes
    static final int TRAQUE = 30 * 20;                         // la fin, où le meurtrier voit le plus proche
    static final int LINGOTS = 10, OR_MAX = 40, OR_DEPART = 24;
    static final int FLECHE = 5 * 20;                          // l'arc du détective se recharge
    static final int CHARGE = 20, REPOS = 5 * 20;              // couteau : l'armer, puis attendre avant de le relancer
    static final double VITESSE = 1.1;                         // blocs par tic du couteau
    static final int ARME = 1, ARC = 2, BOUSSOLE = 4, OR = 8, CARQUOIS = 9;   // les cases

    static final class Role {
        boolean meurtrier, detective;       // détective : celui qui a l'arc qui se recharge, le premier ou un autre
        boolean origine;                    // le détective du début
        int or, recharge = -1, charge, repos;
        boolean arme;                       // il tient bien le clic droit
    }

    private static final class Lame { Location l; Vector v; ArmorStand a; int vie; Combat.Combattant auteur; }

    // Parties jouées depuis la dernière fois dans ce rôle : plus on attend, plus on a de chances.
    static final Map<UUID, int[]> ATTENTES = new HashMap<>();

    final Map<UUID, Role> roles = new HashMap<>();
    final List<Location> departs = new ArrayList<>();
    final List<Lame> lames = new ArrayList<>();
    final Corps corps = new Corps();
    final Passages passages = new Passages(c);
    Item arc;                                // l'arc du détective, par terre
    int tics;
    private Combat.Combattant tueur;         // le meurtrier

    Murder(Combat c) { super(c); }

    Role role(Combat.Combattant m) { return roles.get(m.id); }

    Role enVie(Combat.Combattant m) { return m.present && m.vivant ? role(m) : null; }

    List<Combat.Combattant> innocents() { return c.combattants.values().stream().filter(m -> m != tueur && m.present && m.vivant).toList(); }

    // ---------- départ ----------

    static ItemStack couteau() { return Texte.nomme(Texte.incassable(new ItemStack(Material.IRON_SWORD)), "§cCouteau", "§7Clic droit maintenu : le lancer"); }

    static boolean tientCouteau(Player j) { return j.getItemInHand() != null && j.getItemInHand().getType() == Material.IRON_SWORD; }

    // Au hasard dans la maison, loin les uns des autres.
    @Override Location depart(Combat.Combattant m) {
        Location mieux = null;
        double loin = -1;
        for (int k = 0; k < 40; k++) {
            Location l = lieu(false);
            double d = departs.stream().mapToDouble(x -> x.distanceSquared(l)).min().orElse(1e6);
            if (d > loin) { loin = d; mieux = l; }
            if (d > 15 * 15) break;
        }
        departs.add(mieux);
        mieux.setYaw(degage(mieux));
        return mieux;
    }

    // Vers là où la vue porte le plus loin, pas le nez contre un mur.
    float degage(Location l) {
        int mieux = 0, loin = -1;
        for (int k = 0, d0 = c.pvp.hasard.nextInt(8); k < 8; k++) {
            int yaw = (d0 + k) % 8 * 45, d = 0;
            double a = Math.toRadians(yaw);
            while (d < 12 && !Manoir.plein(c.terrain.monde.getBlockAt((int) Math.floor(l.getX() - Math.sin(a) * (d + 1)), l.getBlockY() + 1, (int) Math.floor(l.getZ() + Math.cos(a) * (d + 1))).getTypeId())) d++;
            if (d > loin) { loin = d; mieux = yaw; }
        }
        return mieux;
    }

    // Une case où l'on marche, au sol d'un étage ; dehors, une fois sur cinq si c'est permis.
    Location lieu(boolean dehors) {
        boolean jardin = dehors && c.pvp.hasard.nextInt(5) == 0;
        while (true) {
            int[] p = Manoir.places.get(c.pvp.hasard.nextInt(Manoir.places.size()));
            boolean dans = Math.abs(p[0]) < Manoir.MX && Math.abs(p[2]) < Manoir.MZ;
            if (dans == jardin || p[1] != Manoir.CAVE + 1 && p[1] != Manoir.RDC + 1 && p[1] != Manoir.ETAGE + 1 && p[1] != Manoir.COMBLES + 1) continue;
            return new Location(c.terrain.monde, c.terrain.ox + p[0] + .5, p[1], c.terrain.oz + p[2] + .5);
        }
    }

    @Override void commencer() {
        tics = 0;
        List<Combat.Combattant> l = new ArrayList<>(c.combattants.values().stream().filter(m -> m.present).toList());
        for (Combat.Combattant m : l) { roles.put(m.id, new Role()); int[] a = ATTENTES.computeIfAbsent(m.id, k -> new int[2]); a[0]++; a[1]++; }
        tueur = tirer(l, 0);
        l.remove(tueur);
        role(tueur).meurtrier = true;
        if (!l.isEmpty()) { Role d = role(tirer(l, 1)); d.detective = d.origine = true; }
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            Role r = role(m);
            if (j == null || r == null) continue;
            String nom = nom(r), but = r.meurtrier ? "§7Tue tout le monde sans te faire voir" : r.detective ? "§7Trouve le meurtrier et abats-le" : "§7Reste en vie, ramasse l'or";
            Texte.titre(j, nom, but, 5, 70, 15);
            j.sendMessage(Texte.PREFIXE + "Tu es " + (r.meurtrier ? "§cle meurtrier" : r.detective ? "§ble détective" : "§ainnocent") + "§f. " + but + ".");
            j.sendMessage(Texte.PREFIXE + "§7Des passages secrets s'ouvrent d'un clic droit sur les murs.");
        }
        for (int i = 0; i < OR_DEPART; i++) semer();
    }

    static String nom(Role r) { return r.meurtrier ? "§cMeurtrier" : r.detective ? "§bDétective" : "§aInnocent"; }

    private Combat.Combattant tirer(List<Combat.Combattant> l, int quoi) {
        int n = c.pvp.hasard.nextInt(l.stream().mapToInt(m -> ATTENTES.get(m.id)[quoi]).sum());
        for (Combat.Combattant m : l) if ((n -= ATTENTES.get(m.id)[quoi]) < 0) { ATTENTES.get(m.id)[quoi] = 0; return m; }
        throw new IllegalStateException();
    }

    void semer() {
        Item i = c.terrain.monde.dropItem(lieu(true).add(0, .2, 0), new ItemStack(Material.GOLD_INGOT));
        i.setVelocity(new Vector());
        i.setPickupDelay(0);
    }

    // ---------- pendant la partie ----------

    @Override void tic() {
        tics++;
        passages.tic();
        corps.tic(c.presents());
        if (tics < ARMES && (ARMES - tics) % 20 == 0 && ARMES - tics <= 100) c.annoncer(Texte.PREFIXE + "§eLe meurtrier a son couteau dans §f" + (ARMES - tics) / 20 + " s");
        if (tics == ARMES) armer();
        if (tics % Math.max(10, 160 / Math.max(1, c.combattants.size())) == 0 && c.terrain.monde.getEntitiesByClass(Item.class).stream().filter(i -> i.getItemStack().getType() == Material.GOLD_INGOT && c.terrain.dedans(i.getLocation())).count() < OR_MAX) semer();
        for (int s : new int[] { 60, 30, 10, 5, 4, 3, 2, 1 }) if (DUREE - tics == s * 20) { c.annoncer(Texte.PREFIXE + "§eFin de la partie dans §f" + s + " s"); c.son(Sound.CLICK, 1); }
        if (tics == DUREE) { gagner(true); return; }
        for (Combat.Combattant m : List.copyOf(c.combattants.values())) {
            Player j = m.joueur();
            Role r = enVie(m);
            if (j == null || r == null) continue;
            if (r.meurtrier) meurtrier(m, j, r); else if (tics >= ARMES) arc(j, r);
        }
        ramasserArc();
        for (Lame l : List.copyOf(lames)) { voler(l); if (c.etat != Combat.Etat.COURS) return; }
        if (tics % 5 == 0) traquer();
    }

    void armer() {
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            Role r = enVie(m);
            if (j == null || r == null) continue;
            if (r.meurtrier) j.getInventory().setItem(ARME, couteau());
            else if (r.detective) donnerArc(j);
        }
        c.annoncer(Texte.PREFIXE + "§cLe meurtrier a son couteau !");
        c.son(Sound.NOTE_PLING, .6f);
    }

    static void donnerArc(Player j) {
        j.getInventory().setItem(ARC, Texte.nomme(Texte.incassable(new ItemStack(Material.BOW)), "§bArc du détective"));
        if (!j.getInventory().contains(Material.ARROW)) j.getInventory().setItem(CARQUOIS, new ItemStack(Material.ARROW));
    }

    // L'arc du détective retrouve sa flèche ; celui payé en or s'en va avec la sienne.
    void arc(Player j, Role r) {
        boolean fleche = j.getInventory().contains(Material.ARROW);
        if (!r.detective) { retirerArc(j, fleche); return; }
        if (fleche) return;
        if (r.recharge < 0) r.recharge = FLECHE;
        else if (--r.recharge == 0) { r.recharge = -1; j.getInventory().setItem(CARQUOIS, new ItemStack(Material.ARROW)); j.setExp(0); return; }
        j.setExp(1 - r.recharge / (float) FLECHE);
    }

    static void retirerArc(Player j, boolean fleche) { if (!fleche && j.getInventory().getItem(ARC) != null) j.getInventory().setItem(ARC, null); }

    void meurtrier(Combat.Combattant m, Player j, Role r) {
        retirerArc(j, j.getInventory().contains(Material.ARROW));
        if (r.repos > 0) { r.repos--; j.setExp(r.repos == 0 ? 0 : 1 - r.repos / (float) REPOS); }
        if (r.charge == 0) return;
        // Il faut garder le clic droit : le jeu montre alors l'épée levée. Relâché trop tôt, ou sur un meuble (le jeu
        // croit s'en servir et ne la lève pas), rien ne part.
        boolean leve = j.isBlocking();
        if (leve) r.arme = true;
        if (!tientCouteau(j) || !leve && (r.arme || r.charge > 4)) { r.charge = 0; j.setExp(0); j.removePotionEffect(PotionEffectType.SLOW); return; }
        j.setExp(Math.min(1, r.charge / (float) CHARGE));
        if (r.charge++ < CHARGE) return;
        r.charge = 0; r.repos = REPOS;
        j.removePotionEffect(PotionEffectType.SLOW);
        lancer(m, j);
    }

    // Le même objet que la boussole des innocents (l'arc par terre) et celle du meurtrier (le plus proche, à la fin).
    void traquer() {
        List<Combat.Combattant> l = innocents();
        boolean fin = DUREE - tics <= TRAQUE || l.size() == 1;
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            Role r = enVie(m);
            if (j == null || r == null) continue;
            Location but = null;
            if (r.meurtrier && fin && tics > ARMES) {
                for (Combat.Combattant x : l) { Player k = x.joueur(); if (k != null && (but == null || k.getLocation().distanceSquared(j.getLocation()) < but.distanceSquared(j.getLocation()))) but = k.getLocation(); }
                if (l.size() == 1 && !j.hasPotionEffect(PotionEffectType.SPEED)) j.addPotionEffect(new PotionEffect(PotionEffectType.SPEED, Integer.MAX_VALUE, 0, true, false));
            } else if (!r.meurtrier && arc != null) but = arc.getLocation();
            boolean a = j.getInventory().getItem(BOUSSOLE) != null;
            if (but == null) { if (a) j.getInventory().setItem(BOUSSOLE, null); continue; }
            j.setCompassTarget(but);
            if (!a) j.getInventory().setItem(BOUSSOLE, Texte.nomme(new ItemStack(Material.COMPASS), r.meurtrier ? "§cInnocent le plus proche" : "§bArc du détective"));
            if (j.getItemInHand() != null && j.getItemInHand().getType() == Material.COMPASS) {
                double h = but.getY() - j.getLocation().getY();
                Texte.barre(j, "§f" + Math.round(but.distance(j.getLocation())) + " m" + (h > 3 ? " §7plus haut" : h < -3 ? " §7plus bas" : ""));
            }
        }
    }

    // ---------- l'or et l'arc par terre ----------

    @Override boolean ramasser(PlayerPickupItemEvent e, Combat.Combattant m) {
        e.setCancelled(true);
        Role r = role(m);
        if (r == null || r.detective || e.getItem().getItemStack().getType() != Material.GOLD_INGOT || e.getItem().isDead()) return true;
        Player j = e.getPlayer();
        r.or += e.getItem().getItemStack().getAmount();
        e.getItem().remove();
        Texte.son(j, Sound.ITEM_PICKUP, .6f, 1.4f);
        if (r.or >= LINGOTS) {
            r.or -= LINGOTS;
            if (j.getInventory().getItem(ARC) == null) j.getInventory().setItem(ARC, Texte.nomme(Texte.incassable(new ItemStack(Material.BOW)), "§eArc", "§7Une seule flèche"));
            ItemStack f = j.getInventory().getItem(CARQUOIS);
            j.getInventory().setItem(CARQUOIS, new ItemStack(Material.ARROW, f == null ? 1 : f.getAmount() + 1));
            Texte.titre(j, "", "§eTu as un arc et une flèche", 0, 40, 10);
            Texte.son(j, Sound.LEVEL_UP, 1, 1.4f);
        }
        j.getInventory().setItem(OR, r.or == 0 ? null : Texte.nomme(new ItemStack(Material.GOLD_INGOT, r.or), "§6Or §f" + r.or + "§7/" + LINGOTS));
        return true;
    }

    @Override boolean jeter(PlayerDropItemEvent e, Combat.Combattant m) { e.setCancelled(true); return true; }

    void tomberArc(Location l) {
        arc = c.terrain.monde.dropItem(l.clone().add(0, .5, 0), new ItemStack(Material.BOW));
        arc.setVelocity(new Vector());
        arc.setPickupDelay(Short.MAX_VALUE);
        for (Player j : c.presents()) { Texte.titre(j, "", "§bL'arc du détective est par terre", 5, 50, 10); Texte.son(j, Sound.NOTE_PLING, 1, .5f); }
        c.annoncer(Texte.PREFIXE + "§bL'arc du détective est par terre. §7La boussole des innocents le montre.");
    }

    void ramasserArc() {
        if (arc == null) return;
        if (tics % 8 == 0) c.terrain.monde.spigot().playEffect(arc.getLocation().add(0, .6, 0), Effect.HAPPY_VILLAGER, 0, 0, .3f, .4f, .3f, 0, 4, 48);
        for (Combat.Combattant m : innocents()) {
            Player j = m.joueur();
            if (j == null || role(m) == null || j.getLocation().distanceSquared(arc.getLocation()) > 1.7 * 1.7) continue;
            arc.remove(); arc = null;
            Role r = role(m);
            r.detective = true; r.or = 0; r.recharge = -1;
            j.getInventory().setItem(OR, null);
            if (tics >= ARMES) donnerArc(j);
            Texte.titre(j, "§bDétective", "§7Tu as repris l'arc", 0, 40, 10);
            c.annoncer(Texte.PREFIXE + "§bQuelqu'un a repris l'arc du détective.");
            return;
        }
    }

    // ---------- le couteau ----------

    @Override boolean clic(PlayerInteractEvent e, Combat.Combattant m) {
        boolean bloc = e.getAction() == Action.RIGHT_CLICK_BLOCK;
        if (!bloc && e.getAction() != Action.RIGHT_CLICK_AIR) return false;
        if (bloc && passages.clic(e.getClickedBlock())) { e.setCancelled(true); return true; }
        Player j = e.getPlayer();
        Role r = role(m);
        if (r == null || !r.meurtrier || !tientCouteau(j)) return false;
        if (bloc) { e.setUseInteractedBlock(Event.Result.DENY); e.setUseItemInHand(Event.Result.ALLOW); }
        if (r.repos > 0) { Texte.barre(j, "§cCouteau dans §f" + Texte.dixieme(r.repos / 20.0) + " s"); return true; }
        if (r.charge == 0) { r.charge = 1; r.arme = false; j.addPotionEffect(new PotionEffect(PotionEffectType.SLOW, CHARGE + 5, 1, true, false), true); }
        return true;
    }

    void lancer(Combat.Combattant m, Player j) {
        Lame l = new Lame();
        l.auteur = m; l.l = j.getEyeLocation().subtract(0, .15, 0); l.v = l.l.getDirection().multiply(VITESSE);
        l.a = c.terrain.monde.spawn(place(l), ArmorStand.class);
        l.a.setVisible(false); l.a.setGravity(false); l.a.setMarker(true); l.a.setArms(true); l.a.setBasePlate(false);
        l.a.setItemInHand(new ItemStack(Material.IRON_SWORD));
        l.a.setRightArmPose(new EulerAngle(Math.toRadians(l.l.getPitch() - 10), 0, 0));
        lames.add(l);
        c.terrain.monde.playSound(j.getLocation(), Sound.IRONGOLEM_THROW, .7f, 1.5f);
    }

    // Le porte-armure est invisible : c'est sa main, à droite et à mi-hauteur, qui suit la trajectoire.
    private static Location place(Lame l) {
        double a = Math.toRadians(l.l.getYaw());
        return l.l.clone().add(Math.cos(a) * .36, -.75, Math.sin(a) * .36);
    }

    void voler(Lame l) {
        Vector pas = l.v.clone().multiply(.25);
        for (int k = 0; k < 4; k++) {
            l.l.add(pas);
            for (Combat.Combattant m : innocents()) {
                Player j = m.joueur();
                if (j == null) continue;
                Location p = j.getLocation();
                double h = l.l.getY() - p.getY();
                if (Math.abs(l.l.getX() - p.getX()) > .5 || Math.abs(l.l.getZ() - p.getZ()) > .5 || h < -.1 || h > 1.95) continue;
                poser(l);
                tuer(m, j, l.auteur, "§7Un couteau t'a touché");
                return;
            }
            if (Manoir.plein(l.l.getBlock().getTypeId())) { c.terrain.monde.playSound(l.l, Sound.ANVIL_LAND, .3f, 2); poser(l); return; }
        }
        if (++l.vie > 60) { poser(l); return; }
        l.a.teleport(place(l));
        c.pvp.suivi(l.a);
    }

    private void poser(Lame l) { l.a.remove(); lames.remove(l); }

    // ---------- morts ----------

    // Rien ne blesse, tout tue : seulement le couteau et les flèches.
    @Override boolean degats(EntityDamageEvent e, Combat.Combattant m, Combat.Combattant x) {
        e.setCancelled(true);
        if (x == null || x == m || !(e instanceof EntityDamageByEntityEvent d) || role(x) == null) return true;
        Player v = (Player) e.getEntity(), a = x.joueur();
        boolean fleche = d.getDamager() instanceof Arrow, criminel = role(x).meurtrier;
        if (!fleche) { if (d.getDamager() == a && criminel && tientCouteau(a)) tuer(m, v, x, "§7Le meurtrier t'a eu"); return true; }
        d.getDamager().remove();
        boolean bavure = !criminel && m != tueur;
        tuer(m, v, x, criminel ? "§7Le meurtrier t'a tiré dessus" : bavure ? "§7Un innocent t'a tiré dessus" : "§7Tu as été démasqué");
        if (bavure && c.etat == Combat.Etat.COURS && a != null && c.actif(a) == x) tuer(x, a, null, "§7Tu as tiré sur un innocent");
        return true;
    }

    private String cause = "";

    void tuer(Combat.Combattant m, Player j, Combat.Combattant par, String pourquoi) {
        m.dernier = par == null ? null : par.id; m.dernierCoup = System.currentTimeMillis();
        cause = pourquoi;
        c.mourir(m, j, false);
    }

    // Une mort ne s'annonce pas : on trouve le corps, ou on voit le compte baisser.
    @Override boolean eliminer(Combat.Combattant m, Player j) {
        Location l = j.getLocation();
        corps.poser(j, c.presents());
        c.terrain.monde.playSound(l, Sound.HURT_FLESH, 1, .8f);
        c.fantome(j, false);
        lacher(m, l);
        corps.taire(j, c.combattants.values().stream().filter(x -> x.present && x.vivant && x.joueur() != null).map(Combat.Combattant::joueur).toList());
        Texte.titre(j, "§cTu es mort", cause, 0, 60, 10);
        cause = "";
        verdict();
        return true;
    }

    private void lacher(Combat.Combattant m, Location l) {
        Role r = role(m);
        if (!r.detective) return;
        r.detective = false;
        if (tueur.present && tueur.vivant) tomberArc(l);
    }

    // Avant que les rôles soient tirés, les règles communes suffisent.
    @Override boolean partir(Combat.Combattant m, Player j) {
        if (role(m) == null) return false;
        lacher(m, j.getLocation());
        verdict();
        return true;
    }

    void verdict() {
        if (c.etat != Combat.Etat.COURS) return;
        if (!tueur.present || !tueur.vivant) gagner(true); else if (innocents().isEmpty()) gagner(false);
    }

    void gagner(boolean innocents) {
        Combat.Equipe a = new Combat.Equipe(0, "Innocents", org.bukkit.ChatColor.GREEN, org.bukkit.DyeColor.LIME), b = new Combat.Equipe(1, "Meurtrier", org.bukkit.ChatColor.RED, org.bukkit.DyeColor.RED);
        for (Combat.Combattant m : c.combattants.values()) { m.equipe = m == tueur ? b : a; m.equipe.membres.add(m); }
        c.equipes.clear();
        c.equipes.add(a); c.equipes.add(b);
        (innocents ? b : a).rang = 2;
        c.finir(innocents ? a : b);
    }

    @Override String fin() { return tueur == null ? null : "§7Le meurtrier était §c" + tueur.nom; }

    @Override String bilan(Combat.Combattant m) {
        Role r = role(m);
        return r == null ? "" : "  §7Tu étais " + (r.meurtrier ? "§cle meurtrier §8· §7tués §f" + m.tues : r.origine ? "§ble détective" : "§ainnocent") + (m.tenu >= 0 ? " §8· §7tenu §f" + Texte.temps(m.tenu) : "");
    }

    @Override void tempsEcoule() { gagner(true); }

    @Override void fermer() { corps.retirer(); }

    // ---------- tableau ----------

    @Override List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        if (tueur == null) { l.add("§7Rôles dans un instant"); return l; }
        Role r = m == null ? null : role(m);
        if (r != null) l.add("§7Rôle " + (r.origine && !r.detective ? "§bDétective" : nom(r)));
        l.add("§7Innocents §f" + innocents().size());
        l.add("§7Temps §f" + Texte.temps(Math.max(0, DUREE - tics + 19) / 20));
        l.add("§7Arc " + (arc != null ? "§eà terre" : c.combattants.values().stream().anyMatch(x -> enVie(x) != null && role(x).detective) ? "§aen main" : "§8perdu"));
        if (r != null && m.vivant && !r.detective) l.add("§7Or §f" + r.or + "§7/" + LINGOTS);
        return l;
    }
}
