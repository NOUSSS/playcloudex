package com.cloudex.pvp;

import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.UUID;
import org.bukkit.Location;
import org.bukkit.configuration.file.FileConfiguration;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.entity.Arrow;
import org.bukkit.entity.Entity;
import org.bukkit.entity.FishHook;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.entity.EntityDamageByEntityEvent;
import org.bukkit.event.entity.EntityDamageEvent;
import org.bukkit.event.player.PlayerVelocityEvent;
import org.bukkit.util.Vector;

// Le recul, calculé ici plutôt que par la 1.8 : même formule, réglable par mode, à la façon de Minemen
// (horizontal franc, vertical bas et constant, donc des combos fluides). Le coup est traité dès l'arrivée
// du paquet et la vitesse part aussitôt : le serveur n'ajoute pas d'attente.
final class Recul implements Listener {
    // friction : ce qu'on garde de l'élan d'avant (divisé) ; sprint : en plus au 1er coup en courant ;
    // enchant : en plus par niveau de Recul ; hautSprint : vertical en plus en courant ; plafond : vertical maximal.
    static final class Profil {
        double friction, horizontal, vertical, sprint, hautSprint, enchant, plafond;
        Profil(double f, double h, double v, double s, double hs, double e, double p) { friction = f; horizontal = h; vertical = v; sprint = s; hautSprint = hs; enchant = e; plafond = p; }
        Map<String, Double> valeurs() {
            Map<String, Double> m = new LinkedHashMap<>();
            m.put("friction", friction); m.put("horizontal", horizontal); m.put("vertical", vertical); m.put("sprint", sprint); m.put("hautSprint", hautSprint); m.put("enchant", enchant); m.put("plafond", plafond);
            return m;
        }
        boolean regler(String cle, double v) {
            switch (cle) {
                case "friction" -> friction = Math.max(1, v);
                case "horizontal" -> horizontal = v;
                case "vertical" -> vertical = v;
                case "sprint" -> sprint = v;
                case "hautSprint" -> hautSprint = v;
                case "enchant" -> enchant = v;
                case "plafond" -> plafond = v;
                default -> { return false; }
            }
            return true;
        }
    }

    final Map<String, Profil> profils = new LinkedHashMap<>();
    final Pvp pvp;

    Recul(Pvp pvp) {
        this.pvp = pvp;
        profils.put("normal", new Profil(2, .6, .361, .327, 0, .4, .361));
        profils.put("sumo", new Profil(2, .527, .361, .327, 0, .4, .361));
        profils.put("boxe", new Profil(2, .527, .361, .327, 0, .4, .361));
        profils.put("combo", new Profil(2, .34, .3, .10, 0, .2, .32));
        profils.put("pont", new Profil(2, .5, .365, .35, 0, .45, .4));
        profils.put("baton", new Profil(2, .4, .38, .3, 0, .5, .42));
    }

    void lire(FileConfiguration c) {
        for (var e : profils.entrySet()) for (String cle : e.getValue().valeurs().keySet()) {
            String k = "recul." + e.getKey() + "." + cle;
            if (c.isSet(k)) e.getValue().regler(cle, c.getDouble(k));
        }
    }

    void ecrire(String profil, FileConfiguration c) {
        for (var v : profils.get(profil).valeurs().entrySet()) c.set("recul." + profil + "." + v.getKey(), v.getValue());
    }

    record Prevu(Vector v, int tic) { }
    final Map<UUID, Prevu> prevus = new HashMap<>();

    static final java.util.Random HASARD = new java.util.Random();

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void coup(EntityDamageByEntityEvent e) {
        if (!(e.getEntity() instanceof Player v)) return;
        Combat c = pvp.combat(v);
        if (c == null) return;
        if (e.getDamager() instanceof Arrow f && f.getShooter() == v) { prevus.put(v.getUniqueId(), new Prevu(propulser(f, v), pvp.tic)); return; }
        Player a;
        boolean corps = e.getDamager() instanceof Player;
        if (corps) a = (Player) e.getDamager();
        else if (e.getDamager() instanceof FishHook f && f.getShooter() instanceof Player p) a = p;
        else if ((e.getDamager() instanceof org.bukkit.entity.Snowball || e.getDamager() instanceof org.bukkit.entity.Egg) && ((org.bukkit.entity.Projectile) e.getDamager()).getShooter() instanceof Player p) a = p;
        else return;   // flèches, explosions : recul de la 1.8 ou celui du mode
        prevus.put(v.getUniqueId(), new Prevu(calculer(profils.get(c.mode.recul), a, v, corps), pvp.tic));
    }

    // Touché par sa propre flèche : la 1.8 pousse de la place du tireur vers celle du touché, donc ici au hasard.
    // Même force, mais dans le sens de la flèche (ou du regard, si elle retombe à la verticale).
    static Vector propulser(Arrow f, Player v) {
        Vector sens = f.getVelocity().setY(0);
        if (sens.length() < .01) { double yaw = Math.toRadians(v.getLocation().getYaw()); sens = new Vector(-Math.sin(yaw), 0, Math.cos(yaw)); }
        int frappe = f.getKnockbackStrength();
        return sens.normalize().multiply(.4 + .6 * frappe).setY(frappe > 0 ? .461 : .361);
    }

    // En 1.8, chaque dégât de brûlure ou de poison protège une demi-seconde : le coup d'épée qui suit ne donne
    // plus aucun recul. On rend au joueur la protection qu'il avait avant, sauf si un coup est passé entre-temps.
    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void brulure(EntityDamageEvent e) {
        if (e.getCause() != EntityDamageEvent.DamageCause.FIRE_TICK && e.getCause() != EntityDamageEvent.DamageCause.POISON) return;
        if (!(e.getEntity() instanceof Player v) || !Regles.franc(v)) return;
        int reste = Math.max(0, v.getNoDamageTicks() - 1);
        double dernier = v.getLastDamage(), degats = e.getDamage();
        pvp.getServer().getScheduler().runTask(pvp, () -> {
            if (v.getLastDamage() > degats) return;
            v.setNoDamageTicks(reste); v.setLastDamage(dernier);
        });
    }

    static Vector calculer(Profil p, Entity a, Player v, boolean corps) {
        Location la = a.getLocation(), lv = v.getLocation();
        double dx = lv.getX() - la.getX(), dz = lv.getZ() - la.getZ(), d = Math.sqrt(dx * dx + dz * dz);
        if (d < 1e-3) { double r = HASARD.nextDouble() * Math.PI * 2; dx = Math.cos(r); dz = Math.sin(r); d = 1; }
        Vector avant = v.getVelocity();
        double x = avant.getX() / p.friction + dx / d * p.horizontal, z = avant.getZ() / p.friction + dz / d * p.horizontal, y = p.vertical;
        if (corps && a instanceof Player j) {
            int niveau = j.getItemInHand() == null ? 0 : j.getItemInHand().getEnchantmentLevel(Enchantment.KNOCKBACK);
            double plus = (j.isSprinting() ? p.sprint : 0) + niveau * p.enchant;
            if (plus > 0) {
                double yaw = Math.toRadians(la.getYaw());
                x -= Math.sin(yaw) * plus;
                z += Math.cos(yaw) * plus;
                if (j.isSprinting()) y += p.hautSprint;
            }
        }
        return new Vector(x, Math.min(y, p.plafond), z);
    }

    @EventHandler(priority = EventPriority.HIGHEST)
    public void vitesse(PlayerVelocityEvent e) {
        Prevu p = prevus.remove(e.getPlayer().getUniqueId());
        if (p != null && pvp.tic - p.tic <= 1) e.setVelocity(p.v);
    }
}
