package com.cloudex.pvp;

import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.UUID;
import io.papermc.paper.event.player.PrePlayerAttackEntityEvent;
import net.minecraft.server.v1_8_R3.AxisAlignedBB;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.MobEffectList;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityVelocity;
import org.bukkit.Location;
import org.bukkit.configuration.file.FileConfiguration;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.entity.Arrow;
import org.bukkit.entity.FishHook;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.entity.EntityDamageByEntityEvent;
import org.bukkit.event.entity.EntityDamageEvent;
import org.bukkit.event.player.PlayerMoveEvent;
import org.bukkit.event.player.PlayerQuitEvent;
import org.bukkit.event.player.PlayerToggleSprintEvent;
import org.bukkit.event.player.PlayerVelocityEvent;
import org.bukkit.util.Vector;

// Le recul, calculé ici plutôt que par la 1.8, réglable par mode. Le même coup doit envoyer à la même distance :
// en 1.8 il va de un à sept blocs, selon des choses que personne ne voit. Trois sont retirées ici : l'adversaire
// en l'air part bien plus loin qu'au sol (enLair), la course ne compte qu'au premier coup (court), et chaque clic de
// celui qui recule coupe son recul (rendre). Le coup est traité dès l'arrivée du paquet et la vitesse part aussitôt.
final class Recul implements Listener {
    // horizontal : le coup de base ; sprint : en plus quand on avance ; enchant : en plus par niveau de Recul ;
    // air : ce qu'on garde de tout ça sur un adversaire en l'air ; vertical : toujours le même ; rendu : la part
    // rendue de ce que ses clics lui font perdre (0 : comme en 1.8).
    static final class Profil {
        double horizontal, sprint, enchant, air, vertical, rendu = 1;
        Profil(double h, double s, double e, double a, double v) { horizontal = h; sprint = s; enchant = e; air = a; vertical = v; }
        Map<String, Double> valeurs() {
            Map<String, Double> m = new LinkedHashMap<>();
            m.put("horizontal", horizontal); m.put("sprint", sprint); m.put("enchant", enchant); m.put("air", air); m.put("vertical", vertical); m.put("rendu", rendu);
            return m;
        }
        boolean regler(String cle, double v) {
            switch (cle) {
                case "horizontal" -> horizontal = v;
                case "sprint" -> sprint = v;
                case "enchant" -> enchant = v;
                case "air" -> air = v;
                case "vertical" -> vertical = v;
                case "rendu" -> rendu = v;
                default -> { return false; }
            }
            return true;
        }
    }

    final Map<String, Profil> profils = new LinkedHashMap<>();
    final Pvp pvp;

    Recul(Pvp pvp) {
        this.pvp = pvp;
        profils.put("normal", new Profil(.6, .25, .4, .63, .361));
        profils.put("sumo", new Profil(.527, .25, .4, .63, .361));
        profils.put("boxe", new Profil(.527, .25, .4, .63, .361));
        profils.put("combo", new Profil(.34, .10, .2, .8, .3));
        profils.put("pont", new Profil(.5, .35, .45, .63, .365));
        profils.put("baton", new Profil(.4, .3, .5, .63, .38));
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

    record Prevu(Vector v, int tic, Profil p, boolean air) { }
    final Map<UUID, Prevu> prevus = new HashMap<>();

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void coup(EntityDamageByEntityEvent e) {
        if (!(e.getEntity() instanceof Player v)) return;
        Combat c = pvp.combat(v);
        if (c == null) return;
        if (e.getDamager() instanceof Arrow f && f.getShooter() == v) { prevus.put(v.getUniqueId(), new Prevu(propulser(f, v), pvp.tic, null, false)); return; }
        Player a;
        boolean corps = e.getDamager() instanceof Player;
        if (corps) a = (Player) e.getDamager();
        else if (e.getDamager() instanceof FishHook f && f.getShooter() instanceof Player j) a = j;
        else if ((e.getDamager() instanceof org.bukkit.entity.Snowball || e.getDamager() instanceof org.bukkit.entity.Egg) && ((org.bukkit.entity.Projectile) e.getDamager()).getShooter() instanceof Player j) a = j;
        else return;   // flèches, explosions : recul de la 1.8 ou celui du mode
        // Un second coup plus fort pendant l'invulnérabilité ne fait pas reculer.
        Profil p = profils.get(c.mode.recul);
        if (!Regles.franc(v)) return;
        boolean air = enLair(v);
        prevus.put(v.getUniqueId(), new Prevu(calculer(p, a, v, corps, air), pvp.tic, p, air));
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

    Vector calculer(Profil p, Player a, Player v, boolean corps, boolean air) {
        Location la = a.getLocation(), lv = v.getLocation();
        double yaw = Math.toRadians(la.getYaw()), rx = -Math.sin(yaw), rz = Math.cos(yaw);
        double dx = lv.getX() - la.getX(), dz = lv.getZ() - la.getZ(), d = Math.sqrt(dx * dx + dz * dz);
        double force = p.horizontal;
        if (corps) {
            // Entre la ligne qui les sépare et le regard ; collés, ou s'ils se sont croisés, le regard seul. Le sens
            // change, pas la force.
            double ligne = d < 1e-3 || dx * rx + dz * rz < 0 ? 0 : Math.min(1, d) / d;
            dx = dx * ligne + rx * .6; dz = dz * ligne + rz * .6;
            force += (court(a) ? p.sprint : 0) + (a.getItemInHand() == null ? 0 : a.getItemInHand().getEnchantmentLevel(Enchantment.KNOCKBACK)) * p.enchant;
        } else if (d < 1e-3) { dx = rx; dz = rz; }
        d = Math.sqrt(dx * dx + dz * dz);
        force *= (air ? p.air : 1) / d;
        return new Vector(dx * force, p.vertical, dz * force);
    }

    // ---------- la course ----------

    // La 1.8 coupe la course à chaque coup, sans le dire au joueur : tant qu'il ne relâche pas la touche, ses coups
    // suivants poussaient bien moins fort. On retient donc ce que son jeu annonce. Relâcher un instant pour garder
    // sa distance ne change rien, ni avancer sans courir (la course du double appui s'arrête à chaque coup).
    final Map<UUID, Integer> courses = new HashMap<>();   // tic où elle s'est arrêtée ; MAX_VALUE : il court

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void course(PlayerToggleSprintEvent e) { courses.put(e.getPlayer().getUniqueId(), e.isSprinting() ? Integer.MAX_VALUE : pvp.tic); }

    @EventHandler public void depart(PlayerQuitEvent e) { UUID u = e.getPlayer().getUniqueId(); courses.remove(u); pas.remove(u); prevus.remove(u); vols.remove(u); }

    boolean court(Player j) {
        Integer fin = courses.get(j.getUniqueId());
        if (fin != null && (fin == Integer.MAX_VALUE || pvp.tic - fin <= 6)) return true;
        Pas p = pas.get(j.getUniqueId());
        double yaw = Math.toRadians(j.getLocation().getYaw());
        return p != null && p.age() < 150 && p.z * Math.cos(yaw) - p.x * Math.sin(yaw) > .1;
    }

    // Le dernier déplacement reçu de chacun, en un tic : le serveur n'en garde pas trace.
    record Pas(double x, double y, double z, long heure) { double age() { return (System.nanoTime() - heure) / 1e6; } }
    final Map<UUID, Pas> pas = new HashMap<>();

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void bouger(PlayerMoveEvent e) {
        UUID u = e.getPlayer().getUniqueId();
        // Pas getFrom : le serveur tait les tout petits déplacements, et ils s'y ajoutent.
        Location avant = e.getPlayer().getLocation();
        Pas p = new Pas(e.getTo().getX() - avant.getX(), e.getTo().getY() - avant.getY(), e.getTo().getZ() - avant.getZ(), System.nanoTime());
        pas.put(u, p);
        Vol w = vols.get(u);
        if (w != null && !w.rendre(((CraftPlayer) e.getPlayer()).getHandle(), p)) vols.remove(u);
    }

    // ---------- au sol ou en l'air ----------

    // Le jeu du joueur freine un recul de presque moitié à son premier pas s'il a les pieds au sol, à peine s'il est
    // en l'air : à vitesse égale, il va moitié plus loin. Ce qui compte est où il sera quand la vitesse lui arrivera,
    // un aller-retour après la dernière position reçue. Une erreur se corrige au premier pas (Vol).
    boolean enLair(Player v) {
        EntityPlayer n = ((CraftPlayer) v).getHandle();
        if (n.onGround) return false;
        Pas p = pas.get(v.getUniqueId());
        return p == null || enLair(n, 0, p.y, (int) ((n.ping + Math.min(50, p.age())) / 50));
    }

    // Monté de « h », puis de « dy » au dernier tic, sera-t-il encore en l'air dans ce nombre de tics ? Sa chute continue
    // comme le jeu la calcule.
    static boolean enLair(EntityPlayer n, double h, double dy, int tics) {
        AxisAlignedBB b = n.getBoundingBox().c(0, h, 0);
        for (int i = 0; i < Math.min(tics, 10); i++) {
            double y = dy = chute(dy);
            for (AxisAlignedBB s : n.world.getCubes(n, b.a(0, dy, 0))) y = s.b(b, y);
            if (y > dy) return false;
            b = b.c(0, y, 0);
        }
        return true;
    }

    static double chute(double dy) { return (dy - .08) * .98; }

    // ---------- les clics de celui qui recule ----------

    // Toucher quelqu'un en courant ralentit : le jeu du joueur coupe son élan à 60 %, recul compris, à chaque clic. Qui
    // clique pendant qu'il recule part donc deux à trois fois moins loin, au hasard de ses clics. On suit son recul pas
    // à pas ; dès qu'un clic l'a coupé, ou qu'il n'était pas en l'air ou au sol comme prévu, on lui renvoie l'élan juste.
    final Map<UUID, Vol> vols = new HashMap<>();

    @EventHandler public void clic(PrePlayerAttackEntityEvent e) { Vol w = vols.get(e.getPlayer().getUniqueId()); if (w != null) w.clic = true; }

    static final class Vol {
        final Vector v; final Profil p; final boolean air;
        final double ux, uz;                // sens du recul
        double x, y, z, justeX, justeZ;     // l'élan attendu au prochain pas, et celui qu'il devrait avoir
        double renvoiX, renvoiZ;            // l'élan renvoyé, tant qu'il n'est pas arrivé (renvoi)
        double manqueX, manqueZ;            // la distance déjà perdue
        int fait;
        boolean renvoi, du, saute, clic;    // du : un élan à renvoyer ; saute : parti d'un saut ; clic : depuis le dernier pas
        final long depart = System.nanoTime();

        Vol(Vector v, Profil p, boolean air) { this.v = v; this.p = p; this.air = air; double d = Math.max(1e-6, Math.hypot(v.getX(), v.getZ())); ux = v.getX() / d; uz = v.getZ() / d; debut(); }

        void debut() { justeX = x = v.getX(); y = v.getY(); justeZ = z = v.getZ(); manqueX = manqueZ = fait = 0; renvoi = du = saute = false; }

        // Un pas de plus. Faux : le recul est fini, ou ce n'est plus lui.
        boolean rendre(EntityPlayer n, Pas pas) {
            double dx = pas.x, dy = pas.y, dz = pas.z, recule = dx * ux + dz * uz;
            // Ce que ses touches changent au plus en un tic.
            double effort = n.onGround ? .13 * (n.hasEffect(MobEffectList.FASTER_MOVEMENT) ? 1.2 + .2 * n.getEffect(MobEffectList.FASTER_MOVEMENT).getAmplifier() : 1) : .026;
            // Ce saut n'était que le sien : le recul n'arrive que maintenant.
            if (saute && fait == 1 && Math.abs(dy - v.getY()) < .001) debut();
            if (fait == 0) {
                // Le recul lui est arrivé, pas avant un aller-retour, quand il monte de la hauteur envoyée ; ou de celle d'un
                // saut, si la touche est tenue pieds au sol : le saut la remplace, et pousse vers l'avant s'il court.
                double age = (System.nanoTime() - depart) / 1e6, saut = .42 + (n.hasEffect(MobEffectList.JUMP) ? .1 * (n.getEffect(MobEffectList.JUMP).getAmplifier() + 1) : 0);
                saute = n.onGround && Math.abs(dy - saut) < .001 && recule > .6 * (x * ux + z * uz) - effort - .23;
                if (age < n.ping - 20 || !saute && Math.abs(dy - y) > .001) { clic = false; return age < 1000; }
                if (saute) effort += .2;
            } else if (Math.abs(dy - y) > .1) return false;
            if (++fait > 8) return false;
            // Ce pas part de l'élan attendu ou de celui qu'on lui a renvoyé, coupé ou non : le plus proche de ce qu'on voit,
            // en comptant qu'il avance s'il clique (sans courir, un clic ne coupe rien, sauf avec un objet Recul).
            double ecart = 1e9, bx = x, bz = z;
            boolean coupe = false, arrive = false;
            for (int i = 0; i < 4; i++) {
                boolean c = i % 2 == 1, r = i > 1;
                double ex = r ? renvoiX : x, ez = r ? renvoiZ : z, elan = ex * ux + ez * uz;
                if (r && !renvoi || c && (!clic || elan < .05)) continue;
                double q = Math.abs(recule - (c ? .6 : 1) * elan + (clic ? effort : 0));
                if (q < ecart && (!c || q < effort + .03)) { ecart = q; coupe = c; arrive = r; bx = ex; bz = ez; }
            }
            if (arrive) renvoi = false;
            boolean rate = fait == 1 && n.onGround == air;
            double reste = coupe ? .6 : 1, tx = dx - reste * bx, tz = dz - reste * bz, frein = n.onGround ? .546 : .91;
            if (Math.hypot(tx, tz) > effort + .03) {   // un mur, un renvoi de trop : on repart de ce qu'il fait
                coupe = rate = du = false; justeX = dx; justeZ = dz; manqueX = manqueZ = 0;
            } else {
                double k = (rate ? air ? 1 / Math.max(.01, p.air) : p.air : 1) * (coupe ? .6 + .4 * p.rendu : 1);
                justeX = justeX * k + tx; justeZ = justeZ * k + tz;
                manqueX += justeX - dx; manqueZ += justeZ - dz;
            }
            justeX *= frein; justeZ *= frein;
            x = dx * frein; y = chute(dy); z = dz * frein;
            clic = false;
            du |= rate || coupe && p.rendu > 0;
            if (!du || saute && fait == 1) return true;
            int tics = n.ping / 50;
            if (!enLair(n, dy, dy, tics + 1)) return false;
            // L'élan juste quand il lui arrivera, et de quoi rattraper d'ici la fin du recul la distance perdue, celle du
            // trajet comprise si aucun autre renvoi n'est en route.
            double garde = Math.pow(.91, tics), perdu = renvoi ? 0 : (1 - garde) / .09, reprise = .09 / (1 - Math.pow(.91, Math.max(4, 11 - fait - tics))), vy = y;
            for (int i = 0; i < tics; i++) vy = chute(vy);
            renvoi = true; du = false;
            renvoiX = justeX * garde + (manqueX + (justeX - x) * perdu) * reprise;
            renvoiZ = justeZ * garde + (manqueZ + (justeZ - z) * perdu) * reprise;
            n.playerConnection.sendPacket(new PacketPlayOutEntityVelocity(n.getId(), renvoiX, vy, renvoiZ));
            return true;
        }
    }

    @EventHandler(priority = EventPriority.HIGHEST)
    public void vitesse(PlayerVelocityEvent e) {
        UUID u = e.getPlayer().getUniqueId();
        Prevu p = prevus.remove(u);
        vols.remove(u);
        if (p == null || pvp.tic - p.tic > 1) return;
        e.setVelocity(p.v);
        if (p.p != null) vols.put(u, new Vol(p.v, p.p, p.air));
    }
}
