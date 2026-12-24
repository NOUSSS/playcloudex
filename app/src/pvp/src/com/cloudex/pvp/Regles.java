package com.cloudex.pvp;

import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import org.bukkit.Bukkit;
import org.bukkit.Effect;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Arrow;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Fireball;
import org.bukkit.entity.Player;
import org.bukkit.entity.Projectile;
import org.bukkit.entity.Snowball;
import org.bukkit.entity.TNTPrimed;
import org.bukkit.event.Cancellable;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.block.Action;
import org.bukkit.event.block.BlockBreakEvent;
import org.bukkit.event.block.BlockBurnEvent;
import org.bukkit.event.block.BlockFadeEvent;
import org.bukkit.event.block.BlockFormEvent;
import org.bukkit.event.block.BlockFromToEvent;
import org.bukkit.event.block.BlockGrowEvent;
import org.bukkit.event.block.BlockIgniteEvent;
import org.bukkit.event.block.BlockPlaceEvent;
import org.bukkit.event.block.BlockSpreadEvent;
import org.bukkit.event.block.LeavesDecayEvent;
import org.bukkit.event.entity.CreatureSpawnEvent;
import org.bukkit.event.entity.EntityChangeBlockEvent;
import org.bukkit.event.entity.EntityDamageByEntityEvent;
import org.bukkit.event.entity.EntityDamageEvent;
import org.bukkit.event.entity.EntityRegainHealthEvent;
import org.bukkit.event.entity.EntityShootBowEvent;
import org.bukkit.event.entity.ExplosionPrimeEvent;
import org.bukkit.event.entity.FoodLevelChangeEvent;
import org.bukkit.event.entity.PotionSplashEvent;
import org.bukkit.event.entity.ProjectileHitEvent;
import org.bukkit.event.entity.ProjectileLaunchEvent;
import org.bukkit.event.hanging.HangingBreakEvent;
import org.bukkit.event.inventory.CraftItemEvent;
import org.bukkit.event.player.PlayerArmorStandManipulateEvent;
import org.bukkit.event.player.PlayerBedEnterEvent;
import org.bukkit.event.player.PlayerBucketEmptyEvent;
import org.bukkit.event.player.PlayerBucketFillEvent;
import org.bukkit.event.player.PlayerDropItemEvent;
import org.bukkit.event.player.PlayerInteractEntityEvent;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.event.player.PlayerItemConsumeEvent;
import org.bukkit.event.player.PlayerMoveEvent;
import org.bukkit.event.player.PlayerPickupItemEvent;
import org.bukkit.event.player.PlayerTeleportEvent;
import org.bukkit.event.player.PlayerToggleFlightEvent;
import org.bukkit.event.weather.WeatherChangeEvent;
import org.bukkit.inventory.ItemStack;
import org.bukkit.metadata.FixedMetadataValue;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;
import org.bukkit.util.Vector;

// Ce qui est permis pendant un combat : dégâts, perles, potions, blocs, explosions. Hors combat, rien ne
// bouge et personne ne se blesse.
final class Regles implements Listener {
    final Pvp pvp;
    final Map<UUID, Long> boules = new HashMap<>();   // délai entre deux boules de feu

    Regles(Pvp pvp) { this.pvp = pvp; }

    static boolean batit(Player j) { return j.getGameMode() == GameMode.CREATIVE && j.isOp(); }

    // Le combattant, si le combat est lancé et qu'il est en vie.
    Combat.Combattant enJeu(Player j) { Combat c = pvp.combat(j); return c == null || c.etat != Combat.Etat.COURS ? null : c.actif(j); }

    // ---------- dégâts ----------

    static Player auteur(EntityDamageEvent e) {
        if (!(e instanceof EntityDamageByEntityEvent x)) return null;
        Entity d = x.getDamager();
        if (d instanceof Player p) return p;
        if (d instanceof Projectile p && p.getShooter() instanceof Player j) return j;
        if (d instanceof TNTPrimed t && t.getSource() instanceof Player j) return j;
        return null;
    }

    @EventHandler(priority = EventPriority.HIGHEST, ignoreCancelled = true)
    public void degats(EntityDamageEvent e) {
        if (!(e.getEntity() instanceof Player v)) { e.setCancelled(true); return; }
        Combat c = pvp.combat(v);
        Combat.Combattant m = enJeu(v);
        if (m == null) { e.setCancelled(true); return; }
        Player a = auteur(e);
        Combat.Combattant x = a == null ? null : c.actif(a);
        if (c.jeu.degats(e, m, x)) return;
        switch (e.getCause()) {
            case VOID, ENTITY_EXPLOSION, BLOCK_EXPLOSION, LIGHTNING -> { e.setCancelled(true); return; }
            case FALL -> { if (!c.mode.chute) { e.setCancelled(true); return; } }
            default -> { }
        }
        if (a != null && (x == null || x != m && (x.equipe == m.equipe || !c.mode.frapper || !c.jeu.frappe(x, m)))) { e.setCancelled(true); return; }
        if (e instanceof EntityDamageByEntityEvent d && d.getDamager() instanceof Fireball) { e.setCancelled(true); return; }
        if (!c.mode.degats) e.setDamage(0);
        if (e.getFinalDamage() < v.getHealth()) return;
        e.setCancelled(true);
        if (x != null && x != m) c.coup(x, m, a, v);
        if (c.etat == Combat.Etat.COURS) c.mourir(m, v, false);
    }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void coup(EntityDamageByEntityEvent e) {
        if (!(e.getEntity() instanceof Player v)) return;
        Combat.Combattant m = enJeu(v);
        Player a = auteur(e);
        Combat c = pvp.combat(v);
        if (m == null || a == null || a == v || c.actif(a) == null) return;
        if (e.getDamager() instanceof Arrow) {
            double reste = Math.max(0, v.getHealth() - e.getFinalDamage());
            Texte.barre(a, "§f" + v.getName() + " §c" + Texte.dixieme(reste / 2) + " ❤");
            Texte.son(a, Sound.SUCCESSFUL_HIT, .6f, 1);
        }
        // Un second coup plus fort pendant l'invulnérabilité n'ajoute que la différence : ce n'est pas un coup.
        if (franc(v)) c.coup(c.actif(a), m, a, v);
    }

    @EventHandler
    public void bras(org.bukkit.event.player.PlayerAnimationEvent e) { Combat.Combattant m = enJeu(e.getPlayer()); if (m != null) pvp.combat(e.getPlayer()).jeu.bras(m, e.getPlayer()); }

    static boolean franc(Player v) { return v.getNoDamageTicks() <= v.getMaximumNoDamageTicks() / 2f; }

    @EventHandler(ignoreCancelled = true)
    public void soin(EntityRegainHealthEvent e) {
        if (!(e.getEntity() instanceof Player j) || e.getRegainReason() != EntityRegainHealthEvent.RegainReason.SATIATED) return;
        Combat c = pvp.combat(j);
        if (c != null && !c.mode.regen) e.setCancelled(true);
    }

    @EventHandler
    public void faim(FoodLevelChangeEvent e) {
        Player j = (Player) e.getEntity();
        Combat.Combattant m = enJeu(j);
        if (m == null || !pvp.combat(j).mode.faim) { e.setCancelled(true); if (m != null && j.getFoodLevel() < 20) j.setFoodLevel(20); }
    }

    // ---------- objets ----------

    // L'objet qui tourne dans une salle d'attente reste au-delà de cinq minutes.
    @EventHandler public void effacer(org.bukkit.event.entity.ItemDespawnEvent e) { if (e.getEntity().getPickupDelay() == Salle.JAMAIS) e.setCancelled(true); }

    @EventHandler(priority = EventPriority.HIGH)
    public void clic(PlayerInteractEvent e) {
        Player j = e.getPlayer();
        if (batit(j)) return;
        if (e.getAction() == Action.PHYSICAL) { e.setCancelled(true); return; }
        Combat c = pvp.combat(j);
        boolean droit = e.getAction() == Action.RIGHT_CLICK_AIR || e.getAction() == Action.RIGHT_CLICK_BLOCK;
        if (c == null) { e.setCancelled(true); if (droit) pvp.accueil.clic(j); return; }
        ItemStack i = e.getItem();
        Material t = i == null ? Material.AIR : i.getType();
        Combat.Combattant m = enJeu(j);
        if (m == null) {
            // Pendant le décompte : on peut boire et manger, rien lancer ni poser, ni ouvrir (un vrai coffre de
            // l'Ender garderait son contenu d'un combat à l'autre).
            if (e.getAction() == Action.RIGHT_CLICK_BLOCK) { e.setUseInteractedBlock(org.bukkit.event.Event.Result.DENY); e.setUseItemInHand(org.bukkit.event.Event.Result.ALLOW); }
            if (t != Material.AIR && !(t == Material.POTION && !splash(i) || t.isEdible())) { e.setCancelled(true); j.updateInventory(); }
            return;
        }
        if (c.jeu.clic(e, m)) return;
        // Pas d'ouverture de porte, coffre ou trappe du décor. Refuser le bloc refuse aussi l'objet en main,
        // sauf à le permettre exprès.
        if (e.getAction() == Action.RIGHT_CLICK_BLOCK) { e.setUseInteractedBlock(org.bukkit.event.Event.Result.DENY); e.setUseItemInHand(org.bukkit.event.Event.Result.ALLOW); }
        if (!droit || i == null) return;
        switch (t) {
            case ENDER_PEARL -> {
                long reste = m.perle - System.currentTimeMillis();
                if (reste > 0) { e.setUseItemInHand(org.bukkit.event.Event.Result.DENY); j.updateInventory(); Texte.barre(j, "§cPerle dans §f" + Texte.dixieme(reste / 1000.0) + " s"); }
            }
            case MUSHROOM_SOUP -> {
                e.setCancelled(true);
                if (j.getHealth() >= j.getMaxHealth()) return;
                j.setHealth(Math.min(j.getMaxHealth(), j.getHealth() + 7));
                j.setItemInHand(new ItemStack(Material.BOWL));
                Texte.son(j, Sound.DRINK, .5f, 1.2f);
            }
            case FIREBALL -> {
                e.setCancelled(true);
                long ici = System.currentTimeMillis();
                if (ici - boules.getOrDefault(j.getUniqueId(), 0L) < 500) return;
                boules.put(j.getUniqueId(), ici);
                retirer(j);
                bouleDeFeu(j);
            }
            default -> { }
        }
    }

    // Faite à la main : setDirection de Bukkit la pousse dix fois trop fort. Le joueur ne reçoit pas sa
    // vitesse de départ avec elle : elle part juste après, sinon il la verrait loin de là où elle est.
    static void bouleDeFeu(Player j) {
        Vector v = j.getLocation().getDirection();
        Location l = j.getEyeLocation();
        var w = ((org.bukkit.craftbukkit.v1_8_R3.CraftWorld) j.getWorld()).getHandle();
        var f = new net.minecraft.server.v1_8_R3.EntityLargeFireball(w);
        f.shooter = ((org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer) j).getHandle();
        f.projectileSource = j;
        f.isIncendiary = false;
        f.setPositionRotation(l.getX(), l.getY(), l.getZ(), l.getYaw(), l.getPitch());
        f.dirX = v.getX() * .1; f.dirY = v.getY() * .1; f.dirZ = v.getZ() * .1;
        f.motX = v.getX() * 1.1; f.motY = v.getY() * 1.1; f.motZ = v.getZ() * 1.1;
        if (w.addEntity(f)) w.getTracker().a(f, new net.minecraft.server.v1_8_R3.PacketPlayOutEntityVelocity(f));
    }

    static boolean splash(ItemStack i) { return (i.getDurability() & 16384) != 0; }

    static void retirer(Player j) { ItemStack i = j.getItemInHand(); if (i.getAmount() > 1) { i.setAmount(i.getAmount() - 1); j.setItemInHand(i); } else j.setItemInHand(null); }

    @EventHandler public void clicEntite(PlayerInteractEntityEvent e) {
        Combat.Combattant m = enJeu(e.getPlayer());
        if (m != null && pvp.combat(e.getPlayer()).jeu.clic(e, m)) return;
        if (!batit(e.getPlayer()) && !(e.getRightClicked() instanceof Player)) e.setCancelled(true);
    }
    @EventHandler public void support(PlayerArmorStandManipulateEvent e) { e.setCancelled(true); }

    @EventHandler
    public void manger(PlayerItemConsumeEvent e) {
        Player j = e.getPlayer();
        ItemStack i = e.getItem();
        if (i.getType() == Material.POTION) {
            // La bouteille vide ne prend pas de place.
            Bukkit.getScheduler().runTask(pvp, () -> { if (j.isOnline() && j.getItemInHand() != null && j.getItemInHand().getType() == Material.GLASS_BOTTLE) j.setItemInHand(null); });
            return;
        }
        if (i.getType() == Material.GOLDEN_APPLE && i.hasItemMeta() && "§6Tête en or".equals(i.getItemMeta().getDisplayName())) {
            Bukkit.getScheduler().runTask(pvp, () -> {
                if (enJeu(j) == null) return;
                j.removePotionEffect(PotionEffectType.REGENERATION);
                j.addPotionEffect(new PotionEffect(PotionEffectType.REGENERATION, 200, 1));
            });
        }
        Combat c = pvp.combat(j);
        // Bridge : la pomme rend tout, tout de suite.
        if (c != null && c.mode.but == Mode.But.PONT && i.getType() == Material.GOLDEN_APPLE)
            Bukkit.getScheduler().runTask(pvp, () -> { if (enJeu(j) != null) { j.setHealth(j.getMaxHealth()); j.removePotionEffect(PotionEffectType.REGENERATION); } });
    }

    @EventHandler(priority = EventPriority.HIGH)
    public void lancer(ProjectileLaunchEvent e) {
        if (!(e.getEntity().getShooter() instanceof Player j)) return;
        Combat.Combattant m = enJeu(j);
        if (m == null) { e.setCancelled(true); return; }
        Combat c = pvp.combat(j);
        if (e.getEntity() instanceof org.bukkit.entity.EnderPearl) m.perle = System.currentTimeMillis() + (long) (c.mode.perle * 1000);
    }

    @EventHandler
    public void tirer(EntityShootBowEvent e) {
        if (!(e.getEntity() instanceof Player j)) return;
        Combat.Combattant m = enJeu(j);
        if (m == null) { e.setCancelled(true); return; }
        if (pvp.combat(j).mode.recharge) m.fleche = pvp.tic + 70;
    }

    @EventHandler
    public void impact(ProjectileHitEvent e) {
        if (e.getEntity() instanceof Arrow a) { Bukkit.getScheduler().runTaskLater(pvp, a::remove, 1); return; }
        if (e.getEntity() instanceof Snowball n && n.getShooter() instanceof Player j) {
            Combat.Combattant m = enJeu(j);
            Combat c = pvp.combat(j);
            if (m == null || !c.mode.cassables.contains(Material.SNOW_BLOCK)) return;
            Vector v = n.getVelocity().normalize().multiply(.4);
            Location l = n.getLocation();
            for (int i = 0; i < 4; i++) { Block b = l.getBlock(); if (b.getType() == Material.SNOW_BLOCK && c.terrain.remis(b.getLocation())) { b.setTypeIdAndData(0, (byte) 0, false); return; } l.add(v); }
        }
    }

    // Une potion de soin lancée sur soi compte en entier dès qu'elle touche à moitié : pas de potion perdue
    // pour un pas de côté.
    @EventHandler(ignoreCancelled = true)
    public void eclat(PotionSplashEvent e) {
        if (!(e.getEntity().getShooter() instanceof Player j)) { e.setCancelled(true); return; }
        Combat c = pvp.combat(j);
        Combat.Combattant m = c == null ? null : c.membre(j);
        if (m == null) { e.setCancelled(true); return; }
        boolean soin = e.getPotion().getEffects().stream().anyMatch(x -> x.getType().equals(PotionEffectType.HEAL));
        for (var v : List.copyOf(e.getAffectedEntities())) {
            Combat.Combattant x = v instanceof Player p && pvp.combat(p) == c ? c.actif(p) : null;
            if (x == null) { e.setIntensity(v, 0); continue; }
            if (soin && v == j && e.getIntensity(v) >= .5) e.setIntensity(v, 1);
            if (!soin && x.equipe == m.equipe && nuisible(e)) e.setIntensity(v, 0);
        }
        if (soin) { m.soins++; if (e.getIntensity(j) < .5 || j.getHealth() >= j.getMaxHealth()) m.soinsRates++; }
    }

    static boolean nuisible(PotionSplashEvent e) { return e.getPotion().getEffects().stream().anyMatch(x -> x.getType().equals(PotionEffectType.POISON) || x.getType().equals(PotionEffectType.SLOW) || x.getType().equals(PotionEffectType.HARM) || x.getType().equals(PotionEffectType.WEAKNESS)); }

    @EventHandler
    public void jeter(PlayerDropItemEvent e) {
        if (batit(e.getPlayer())) return;
        Material t = e.getItemDrop().getItemStack().getType();
        if (enJeu(e.getPlayer()) == null || pvp.combat(e.getPlayer()).mode.fixe || !pvp.combat(e.getPlayer()).mode.jeter && (t.name().endsWith("_SWORD") || t == Material.STICK || t.name().endsWith("_AXE") && !t.name().contains("PICK") || t == Material.SHEARS)) { e.setCancelled(true); return; }
        if (t == Material.BOWL || t == Material.GLASS_BOTTLE) e.getItemDrop().remove();
    }

    @EventHandler public void ramasser(PlayerPickupItemEvent e) { Combat.Combattant m = enJeu(e.getPlayer()); if (m == null) e.setCancelled(true); else pvp.combat(e.getPlayer()).jeu.ramasser(e, m); }
    @EventHandler public void fabriquer(CraftItemEvent e) { if (!batit((Player) e.getWhoClicked())) e.setCancelled(true); }
    @EventHandler public void portail(org.bukkit.event.player.PlayerPortalEvent e) { e.setCancelled(true); }
    @EventHandler public void dormir(PlayerBedEnterEvent e) { e.setCancelled(true); }

    // ---------- déplacements ----------

    @EventHandler(ignoreCancelled = true)
    public void perle(PlayerTeleportEvent e) {
        // Le menu des spectateurs de la 1.8 : seulement vers qui est dans l'arène qu'il regarde.
        if (e.getCause() == PlayerTeleportEvent.TeleportCause.SPECTATE) { Combat r = pvp.combat(e.getPlayer()); if (r != null && !r.terrain.proche(e.getTo())) e.setCancelled(true); return; }
        if (e.getCause() != PlayerTeleportEvent.TeleportCause.ENDER_PEARL) return;
        Player j = e.getPlayer();
        Combat.Combattant m = enJeu(j);
        if (m == null) { e.setCancelled(true); return; }
        Combat c = pvp.combat(j);
        Location to = e.getTo();
        if (c.terrain.dedans(to) && to.getY() <= c.terrain.carte.yMax + 8) return;
        e.setCancelled(true);
        m.perle = 0; j.setExp(0); j.setLevel(0);
        if (!c.jeu.rendrePerle(m, j)) j.getInventory().addItem(new ItemStack(Material.ENDER_PEARL));
        Texte.barre(j, "§cHors de l'arène : perle rendue");
    }

    // Celui qui est figé par le décompte (Combat.figer), ou null.
    Combat.Combattant fige(Player j) {
        Combat c = pvp.combat(j);
        if (c == null || c.etat != Combat.Etat.DECOMPTE || !c.mode.figer || c.libre) return null;
        Combat.Combattant m = c.actif(j);
        return m == null || m.place == null ? null : m;
    }

    // Deux appuis sur saut arrêtent le vol : on le remet, d'une place arrêtée (sinon il retombe et recommence).
    @EventHandler
    public void voler(PlayerToggleFlightEvent e) {
        Combat.Combattant m = fige(e.getPlayer());
        if (m == null || e.isFlying()) return;
        e.setCancelled(true);
        Location l = m.place.clone(), ici = e.getPlayer().getLocation();
        l.setYaw(ici.getYaw()); l.setPitch(ici.getPitch());
        e.getPlayer().teleport(l);
    }

    // Rien n'est construit au-delà : on n'y va ni en combat ni en spectateur. Au lobby, qui en est sorti attend qu'on l'y
    // ramène (Pvp.placer).
    @EventHandler(priority = EventPriority.LOW, ignoreCancelled = true)
    public void sortir(PlayerMoveEvent e) {
        Player j = e.getPlayer();
        Combat c = pvp.combat(j);
        if (c == null) { if (j.getGameMode() == GameMode.ADVENTURE && pvp.dehors(j)) e.setCancelled(true); return; }
        if (c.terrain.proche(e.getTo())) return;
        Location l = c.terrain.proche(j.getLocation()) ? j.getLocation() : c.terrain.centre(c.terrain.carte.vue);
        l.setYaw(e.getTo().getYaw()); l.setPitch(e.getTo().getPitch());
        e.setTo(l);
    }

    // Figé pendant le décompte. La vitesse nulle suffit ; ceci ne rattrape que ce qui passe quand même.
    @EventHandler(ignoreCancelled = true)
    public void bouger(PlayerMoveEvent e) {
        Combat.Combattant m = fige(e.getPlayer());
        if (m == null) return;
        double dx = e.getTo().getX() - m.place.getX(), dy = e.getTo().getY() - m.place.getY(), dz = e.getTo().getZ() - m.place.getZ();
        if (dx * dx + dy * dy + dz * dz < .25) return;
        Location l = m.place.clone();
        l.setYaw(e.getTo().getYaw()); l.setPitch(e.getTo().getPitch());
        e.setTo(l);
    }

    // ---------- blocs ----------

    static long cle(Block b) { return (b.getX() & 0x3FFFFFFL) << 38 | (b.getZ() & 0x3FFFFFFL) << 12 | b.getY(); }

    // Peut-on poser ici ? Pas devant un but ni sur une apparition : personne ne se retrouve enfermé.
    boolean posable(Combat c, Block b, Player j) {
        Carte k = c.terrain.carte;
        double x = b.getX() - c.terrain.ox + .5, z = b.getZ() - c.terrain.oz + .5;
        int y = b.getY();
        if (y > k.yMax) { Texte.barre(j, "§cHauteur maximale"); return false; }
        if (y < k.yMin || !c.terrain.remis(b.getLocation()) || !k.dedans.test(x, z)) { Texte.barre(j, "§cHors de l'arène"); return false; }
        // En Hikabrain rien ne se pose plus haut que la plateforme de départ : aucun risque, et l'on bâtit contre le mur du fond.
        if (!c.chacun && k.type != Carte.Type.HIKA && Math.abs(x - .5) <= Math.max(2.1, k.demiRang(c.equipes) + .6) && Math.abs(Math.abs(z - .5) - k.departZ) <= 1.1 && y >= k.departY - 1 && y < k.departY + 3 && c.mode.but != Mode.But.ELIMINATION) return false;
        if (k.but != null) for (int n = 0; n < 2; n++) { Carte.Zone g = k.but(n); if (x > g.x0() - 1 && x < g.x1() + 1 && z > g.z0() - 1 && z < g.z1() + 1 && y < g.y1() + 4) return false; }
        return true;
    }

    @EventHandler(priority = EventPriority.HIGH, ignoreCancelled = true)
    public void poser(BlockPlaceEvent e) {
        Player j = e.getPlayer();
        if (batit(j) && pvp.combat(j) == null) return;
        Combat.Combattant m = enJeu(j);
        Combat c = pvp.combat(j);
        Block b = e.getBlock();
        if (m != null && c.jeu.poser(e, m)) return;
        if (m == null || !c.mode.construire || !posable(c, b, j)) { e.setCancelled(true); return; }
        if (b.getType() == Material.TNT) {
            e.setCancelled(true);
            retirer(j);
            TNTPrimed t = c.terrain.monde.spawn(b.getLocation().add(.5, 0, .5), TNTPrimed.class);
            t.setFuseTicks(45);
            t.setMetadata("auteur", new FixedMetadataValue(pvp, j.getUniqueId()));
            return;
        }
        c.poses.add(cle(b));
    }

    @EventHandler(priority = EventPriority.HIGH, ignoreCancelled = true)
    public void casser(BlockBreakEvent e) {
        Player j = e.getPlayer();
        if (batit(j) && pvp.combat(j) == null) return;
        e.setExpToDrop(0);
        Combat.Combattant m = enJeu(j);
        Combat c = pvp.combat(j);
        Block b = e.getBlock();
        if (m != null && c.jeu.casser(e, m)) return;
        e.setCancelled(true);
        if (m == null || !c.mode.construire || !c.terrain.remis(b.getLocation())) return;
        Material t = b.getType();
        if (t == Material.BED_BLOCK) { if (c.mode.cassables.contains(t)) c.casserLit(m, b); return; }
        boolean pose = c.poses.contains(cle(b)), roche = c.mode.but == Mode.But.ELIMINATION && c.mode.voirSante && b.getY() > Chantier.SOL && (t == Material.COBBLESTONE || t == Material.STONE || t == Material.OBSIDIAN);
        if (!pose && !roche && !(c.mode.cassables.contains(t) && c.terrain.fragile(b))) return;
        // Le bloc revient droit dans l'inventaire : rien ne traîne, rien à ramasser.
        c.poses.remove(cle(b));
        ItemStack rendu = t == Material.SNOW_BLOCK ? new ItemStack(Material.SNOW_BALL, 2) : t == Material.STONE ? new ItemStack(Material.COBBLESTONE) : new ItemStack(t, 1, b.getData());
        e.setCancelled(false);
        b.setTypeIdAndData(0, (byte) 0, true);
        if (t != Material.OBSIDIAN) j.getInventory().addItem(rendu);
    }

    @EventHandler(ignoreCancelled = true)
    public void vider(PlayerBucketEmptyEvent e) {
        Block b = e.getBlockClicked().getRelative(e.getBlockFace());
        if (batit(e.getPlayer()) && pvp.combat(e.getPlayer()) == null) return;
        Combat.Combattant m = enJeu(e.getPlayer());
        Combat c = pvp.combat(e.getPlayer());
        if (m == null || !c.mode.construire || !posable(c, b, e.getPlayer())) { e.setCancelled(true); e.getPlayer().updateInventory(); }
    }

    @EventHandler(ignoreCancelled = true)
    public void remplir(PlayerBucketFillEvent e) {
        if (batit(e.getPlayer()) && pvp.combat(e.getPlayer()) == null) return;
        Combat.Combattant m = enJeu(e.getPlayer());
        Combat c = pvp.combat(e.getPlayer());
        if (m == null || !c.mode.construire || !c.terrain.dedans(e.getBlockClicked().getLocation())) { e.setCancelled(true); e.getPlayer().updateInventory(); }
    }

    // Les liquides ne coulent que dans une arène en cours, jamais dans le décor.
    @EventHandler(ignoreCancelled = true)
    public void couler(BlockFromToEvent e) {
        Location l = e.getToBlock().getLocation().add(.5, 0, .5);
        Terrain t = pvp.terrain(l);
        if (t == null || !t.occupe || !t.dedans(l) || l.getY() < t.carte.yMin) e.setCancelled(true);
    }

    // ---------- explosions ----------

    // Avant l'explosion de la 1.8, qui pousserait les joueurs à sa façon.
    @EventHandler(priority = EventPriority.HIGH)
    public void exploser(ExplosionPrimeEvent e) {
        e.setCancelled(true);
        Entity s = e.getEntity();
        Location l = s.getLocation();
        Terrain t = pvp.terrain(l);
        Combat c = t == null ? null : pvp.surTerrain(t);
        if (c == null) return;
        UUID auteur = s instanceof Fireball f && f.getShooter() instanceof Player p ? p.getUniqueId() : s.hasMetadata("auteur") ? (UUID) s.getMetadata("auteur").get(0).value() : null;
        s.remove();
        souffle(c, l, auteur, s instanceof TNTPrimed);
    }

    // Souffle maison : casse les blocs posés, blesse peu et projette fort, comme il faut pour sauter avec.
    void souffle(Combat c, Location l, UUID auteur, boolean tnt) {
        // Une explosion de puissance 0 ne montre rien chez les joueurs : le bruit et la fumée partent à part.
        l.getWorld().playSound(l, Sound.EXPLODE, 3, .8f + pvp.hasard.nextFloat() * .3f);
        l.getWorld().spigot().playEffect(l, Effect.EXPLOSION_LARGE, 0, 0, .8f, .8f, .8f, 0, tnt ? 10 : 6, 64);
        if (c.etat != Combat.Etat.COURS) return;
        double r = tnt ? 3.2 : 2.6;
        for (int x = (int) -r - 1; x <= r + 1; x++) for (int y = (int) -r - 1; y <= r + 1; y++) for (int z = (int) -r - 1; z <= r + 1; z++) {
            Block b = l.getBlock().getRelative(x, y, z);
            if (b.getType() == Material.AIR || !c.terrain.remis(b.getLocation()) || b.getLocation().add(.5, .5, .5).distance(l) > r - (b.getType() == Material.WOOD ? 1 : 0) + pvp.hasard.nextDouble() * .4 - .2) continue;
            if (c.jeu.fragile(b, tnt) && (c.poses.remove(cle(b)) || c.mode.cassables.contains(b.getType()) && c.terrain.fragile(b))) b.setTypeIdAndData(0, (byte) 0, false);
        }
        for (Combat.Combattant m : List.copyOf(c.combattants.values())) {
            Player j = m.joueur();
            if (j == null || c.actif(j) == null) continue;
            Location p = j.getLocation().add(0, .9, 0);
            double d = p.distance(l), portee = tnt ? 5 : 4;
            if (d > portee) continue;
            Combat.Combattant a = auteur == null ? null : c.combattants.get(auteur);
            if (a != null && a != m && a.equipe == m.equipe) continue;
            double f = 1 - d / portee * .6;
            Vector v = p.toVector().subtract(l.toVector()).setY(0);
            if (v.lengthSquared() < 1e-4) v = j.getLocation().getDirection().setY(0);
            v.normalize().multiply((tnt ? 1.5 : 1.25) * f).setY((tnt ? 1.0 : .85) * f);
            if (a != null && a != m) { m.dernier = a.id; m.dernierCoup = System.currentTimeMillis(); }
            j.setNoDamageTicks(0);
            c.blesser(m, j, a == m ? 1 : (tnt ? 5 : 3) * f);
            if (c.etat != Combat.Etat.COURS) return;
            if (c.actif(j) == null) continue;
            j.setNoDamageTicks(0);
            j.setFallDistance(-6);
            j.setVelocity(v);
        }
    }

    // ---------- le décor ne bouge pas ----------

    void non(Cancellable e) { e.setCancelled(true); }
    @EventHandler public void feu(BlockIgniteEvent e) { non(e); }
    @EventHandler public void bruler(BlockBurnEvent e) { non(e); }
    @EventHandler public void fondre(BlockFadeEvent e) { non(e); }
    @EventHandler public void pousser(BlockGrowEvent e) { non(e); }
    @EventHandler public void repandre(BlockSpreadEvent e) { non(e); }
    @EventHandler public void feuilles(LeavesDecayEvent e) { non(e); }
    @EventHandler public void cadre(HangingBreakEvent e) { non(e); }
    @EventHandler public void meteo(WeatherChangeEvent e) { if (e.toWeatherState()) non(e); }
    @EventHandler public void chute(EntityChangeBlockEvent e) { non(e); }
    @EventHandler public void former(BlockFormEvent e) {
        // Le pavé et l'obsidienne de BuildUHC, oui ; la neige et la glace, non.
        Material t = e.getNewState().getType();
        if (t == Material.SNOW || t == Material.ICE) non(e);
    }
    @EventHandler public void creature(CreatureSpawnEvent e) { if (e.getSpawnReason() != CreatureSpawnEvent.SpawnReason.CUSTOM) non(e); }
}
