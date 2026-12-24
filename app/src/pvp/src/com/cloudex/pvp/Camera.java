package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.EntityTrackerEntry;
import net.minecraft.server.v1_8_R3.PacketPlayOutCamera;
import org.bukkit.Bukkit;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.Listener;
import org.bukkit.event.player.PlayerAnimationEvent;

// Un spectateur suit un joueur, par ses yeux : clic gauche pour le premier puis le suivant, accroupi pour voler. La
// vue est celle de la 1.8 (setSpectatorTarget), qui ne sait ni changer de joueur ni en rejoindre un hors de vue.
final class Camera implements Listener {
    static final int PAUSE = 6;          // tics sans clic avant celui qui compte : qui meurt en frappant ne part pas dans les yeux d'un autre
    static final int CALME = 20;         // de même, tics après être devenu spectateur
    static final int AIDE = 200;         // tics où l'aide reste affichée
    static final double SAUT = 64;       // blocs en un tic : la vue ne tient pas, il faut le rejoindre
    static final int RATTRAPE = 60;      // tics pour rejoindre quelqu'un au loin, avant d'abandonner

    private static final class Vue {
        final Combat c;
        UUID cible;                      // qui il suit, ou va suivre
        boolean dedans;                  // il est dans ses yeux ; sinon il le rejoint
        Location ou;                     // où était celui qu'il suit, au tic d'avant
        boolean demande;                 // il vient de cliquer
        int depuis, clic, aide;          // tics : devenu spectateur ou parti rejoindre, dernier clic, début de l'aide
        Vue(Combat c, int tic) { this.c = c; depuis = clic = aide = tic; }
    }

    private final Pvp pvp;
    private final Map<UUID, Vue> vues = new HashMap<>();

    Camera(Pvp pvp) { this.pvp = pvp; }

    boolean suit(Player j) { Vue v = vues.get(j.getUniqueId()); return v != null && v.cible != null || j.getSpectatorTarget() != null; }

    // Qui va réapparaître attend sa place : dans les yeux d'un adversaire, il en apprendrait trop.
    private static boolean permis(Player j, Combat c) { Combat.Combattant m = c.membre(j); return c.etat != Combat.Etat.FINI && (m == null || m.retour < 0); }

    // Ceux qu'il peut suivre, les siens d'abord. Jamais un joueur qu'on lui cache.
    private static List<Player> cibles(Player j, Combat c) {
        Combat.Combattant m = c.membre(j);
        List<Combat.Combattant> l = new ArrayList<>(c.combattants.values());
        if (m != null) l.sort(Comparator.comparing(x -> x.equipe != m.equipe));
        List<Player> r = new ArrayList<>();
        for (Combat.Combattant x : l) { Player p = x.joueur(); if (p != null && p != j && c.actif(p) == x && p.getGameMode() != GameMode.SPECTATOR && j.canSee(p) && c.jeu.suivable(x)) r.add(p); }
        return r;
    }

    // Le jeu donne un coup dans le vide à chaque clic gauche, même en spectateur. Un clic sur quelqu'un le vise déjà :
    // on attend de voir (tic).
    @EventHandler
    public void clic(PlayerAnimationEvent e) {
        Vue v = vues.get(e.getPlayer().getUniqueId());
        if (v == null) return;
        if (pvp.tic - v.clic >= PAUSE && pvp.tic - v.depuis >= (v.cible == null ? CALME : 0)) v.demande = true;
        v.clic = pvp.tic;
    }

    void tic() {
        vues.keySet().removeIf(u -> Bukkit.getPlayer(u) == null);
        for (Player j : Bukkit.getOnlinePlayers()) {
            Combat c = pvp.combat(j);
            if (c == null || j.getGameMode() != GameMode.SPECTATOR) { vues.remove(j.getUniqueId()); continue; }
            Vue v = vues.get(j.getUniqueId());
            if (v == null || v.c != c) vues.put(j.getUniqueId(), v = new Vue(c, pvp.tic));
            suivre(j, c, v);
        }
    }

    private void suivre(Player j, Combat c, Vue v) {
        boolean demande = v.demande;
        v.demande = false;
        if (!permis(j, c)) {
            // À la fin, il garde la vue qu'il a, sauf celle de quelqu'un qui rentre au lobby.
            if (c.etat != Combat.Etat.FINI || j.getSpectatorTarget() instanceof Player p && pvp.combat(p) != c) lacher(j, c, v);
            return;
        }
        List<Player> l = cibles(j, c);
        Player x = v.cible == null ? null : Bukkit.getPlayer(v.cible);
        Entity vu = j.getSpectatorTarget();
        if (vu != null && !(v.dedans && vu.getUniqueId().equals(v.cible))) {
            // Cliqué droit sur quelqu'un. Un marchand du Bedwars ou une TNT ne se suivent pas.
            if (vu instanceof Player p && l.contains(p)) { v.cible = p.getUniqueId(); v.dedans = true; v.ou = null; dire(j, c, p, l); return; }
            j.setSpectatorTarget(v.dedans ? x : null);
        }
        // Accroupi. En vol, cette touche fait descendre : il part d'un peu plus haut, sinon il finit sous le sol.
        if (v.dedans && x != null && j.getSpectatorTarget() == null) { liberer(v); x = null; j.teleport(j.getLocation().add(0, 2, 0)); }
        if (v.cible != null && !l.contains(x)) {
            // Il va réapparaître : on l'attend. Sinon, au suivant.
            Combat.Combattant m = c.combattants.get(v.cible);
            if (x == null || m == null || !m.present || m.retour < 0) { suivant(j, c, v, l); return; }
        }
        if (demande) { suivant(j, c, v, l); return; }
        if (x == null) {
            if (!l.isEmpty() && pvp.tic % 20 == 0 && (pvp.tic - v.aide < AIDE || c.jeu.fantomes())) Texte.barre(j, "§7Clic gauche : suivre un joueur §8· §f/spawn §7pour quitter");
            return;
        }
        if (!v.dedans) {
            if (pvp.tic - v.depuis > RATTRAPE) { liberer(v); return; }
            if (!affiche(j, x) || j.isSneaking()) return;
            j.setSpectatorTarget(x);
            v.dedans = true; v.ou = x.getLocation();
            dire(j, c, x, l);
            return;
        }
        // Un portail du Deathrun : son jeu oublie ce joueur, parti d'un coup hors de ce qu'il a chargé, et le serveur
        // ne le sait pas.
        Location ici = x.getLocation();
        boolean saut = v.ou != null && v.ou.distanceSquared(ici) > SAUT * SAUT;
        v.ou = ici;
        if (saut) { suivi(x).clear(Fantomes.nms(j)); rejoindre(j, v, x); return; }
        // Le jeu quitte sa vue sans le dire quand on lui retire puis lui remet ce joueur (téléporté, Combat.montrer).
        if (pvp.tic % 10 == 0) Fantomes.nms(j).playerConnection.sendPacket(new PacketPlayOutCamera(Fantomes.nms(x)));
        if (pvp.tic % 40 == 0) dire(j, c, x, l);
    }

    private void liberer(Vue v) { v.cible = null; v.dedans = false; v.aide = pvp.tic; }

    // Il a pu être emmené au lobby par celui qu'il suivait.
    private void lacher(Player j, Combat c, Vue v) {
        liberer(v);
        if (j.getSpectatorTarget() != null) j.setSpectatorTarget(null);
        if (!c.terrain.proche(j.getLocation())) j.teleport(c.terrain.centre(c.terrain.carte.vue));
    }

    private void suivant(Player j, Combat c, Vue v, List<Player> l) {
        int i = -1;
        for (int k = 0; k < l.size(); k++) if (l.get(k).getUniqueId().equals(v.cible)) i = k;
        if (l.isEmpty()) { lacher(j, c, v); return; }
        Player x = l.get((i + 1) % l.size());
        if (v.dedans && x.getUniqueId().equals(v.cible)) return;
        v.cible = x.getUniqueId();
        v.ou = null;
        v.dedans = affiche(j, x) && !j.isSneaking();
        if (v.dedans) { j.setSpectatorTarget(x); dire(j, c, x, l); } else rejoindre(j, v, x);
    }

    // Trop loin, son jeu ne le connaît pas encore : il y va d'abord, et prend sa vue ensuite (suivre).
    private void rejoindre(Player j, Vue v, Player x) {
        v.dedans = false;
        v.depuis = pvp.tic;
        j.setSpectatorTarget(null);
        j.teleport(x.getLocation());
    }

    private static EntityTrackerEntry suivi(Player x) { EntityPlayer e = Fantomes.nms(x); return e.u().getTracker().trackedEntities.get(e.getId()); }

    // Le jeu de j a reçu ce joueur.
    private static boolean affiche(Player j, Player x) { EntityTrackerEntry t = suivi(x); return t != null && t.trackedPlayers.contains(Fantomes.nms(j)); }

    // Rôles cachés : pas de nom, comme au-dessus des têtes.
    private void dire(Player j, Combat c, Player x, List<Player> l) {
        Texte.barre(j, (c.mode.secret ? "" : pvp.affichage.couleur(j, c, x) + x.getName() + " §8· ") + (l.size() > 1 ? "§7clic gauche : suivant §8· " : "") + "§7accroupi : voler");
    }
}
