package com.cloudex.pvp;

import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Color;
import org.bukkit.Effect;
import org.bukkit.FireworkEffect;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.ArmorStand;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Firework;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.FireworkMeta;

// Le podium du Deathrun : une scène dans le ciel, à côté de la dernière île, bâtie à la fin de la course et défaite
// après. Tout le monde y est réuni, puis les marches sortent de la troisième à la première.
final class Podium {
    record Place(Combat.Combattant m, String temps, ItemStack tete) { }

    static final int RAYON = 11, HAUT = 16, DEBUT = 30, PAS = 30, FETE = 160;   // tics avant la première marche, entre deux, puis la fête
    private static final int[] COTE = { 0, -3, 3 }, MARCHE = { 3, 2, 1 };        // du premier au troisième : où, et sur combien de blocs
    private static final String[] RANG = { "§6§l1er", "§f§l2e", "§c§l3e" };
    private static final B[] METAL = { OR, B.de(Material.IRON_BLOCK), argile(1) };
    private static final Material[] TORSE = { Material.GOLD_CHESTPLATE, Material.IRON_CHESTPLATE, Material.LEATHER_CHESTPLATE };

    private final Combat c;
    private final Bati r;                       // au milieu de la scène, h = 0 le sol ; v va vers les marches
    private final Acte.Style s;
    private final List<Place> places;
    private final Monde.Pinceau pinceau;
    private final Chantier k;
    private final List<Entity> poses = new ArrayList<>();
    private int t;

    Podium(Combat c, Bati r, Acte.Style s, List<Place> places) {
        this.c = c; this.s = s; this.places = places.subList(0, Math.min(3, places.size()));
        pinceau = new Monde.Pinceau(c.terrain.monde);
        k = new Chantier(pinceau, c.terrain.ox, c.terrain.oz, 7);
        this.r = r.sur(k);
        batir();
        pinceau.finir();
        for (int u = -RAYON; u <= RAYON; u++) for (int v = -RAYON; v <= RAYON; v++) for (int h = -RAYON; h <= HAUT; h++) if (!this.r.vide(u, h, v)) prevenir(u, h, v);
        int n = 0;
        List<Player> l = c.presents();
        for (Player j : l) {
            boolean public_ = c.membre(j) == null;   // venu regarder : il reste spectateur
            if (!public_) { c.pvp.neuf(j); c.eclairer(j); j.setGameMode(GameMode.ADVENTURE); }
            if (public_) j.setSpectatorTarget(null);
            j.teleport(public_ ? lieu(0, 4, -8, false) : gradin(n++, l.size()));
            Texte.titre(j, "§6§lPodium", "", 0, DEBUT, 5);
        }
        c.montrer();
    }

    int duree() { return DEBUT + PAS * (places.size() - 1) + FETE; }

    private void prevenir(int u, int h, int v) { pinceau.w.notify(new net.minecraft.server.v1_8_R3.BlockPosition(k.ox + r.wx(u, v), r.y + h, k.oz + r.wz(u, v))); }

    private Location lieu(double u, double h, double v, boolean face) {
        int q = face ? -1 : 1;
        return new Location(c.terrain.monde, k.ox + r.x + u * r.ux + v * r.vx + .5, r.y + h, k.oz + r.z + u * r.uz + v * r.vz + .5, (float) Math.toDegrees(Math.atan2(-q * r.vx, q * r.vz)), 0);
    }

    // Devant les marches, par rangées de cinq.
    private Location gradin(int n, int total) { int range = n / 5, large = Math.min(5, total - range * 5); return lieu((n % 5 - (large - 1) / 2.0) * 2, 1, -4 - range * 2, false); }

    // ---------- la scène ----------

    private void batir() {
        for (int u = -RAYON; u <= RAYON; u++) for (int v = -RAYON; v <= RAYON; v++) {
            double d = Math.hypot(u, v);
            if (d > RAYON) continue;
            boolean bord = d > RAYON - 1;
            r.bloc(u, 0, v, bord ? s.bord() : d > RAYON - 2.2 ? s.accent() : Acte.choix(k, s.sol(), u, 0, v));
            for (int h = 1; h < RAYON && d < RAYON - h * 1.15 + 1; h++) r.bloc(u, -h, v, d > RAYON - h * 1.15 - 1 ? s.bord() : Acte.choix(k, s.mur(), u, h, v));
            if (bord) r.bloc(u, 1, v, s.grille());
        }
        for (int q = -1; q <= 1; q += 2) for (int v : new int[] { -7, 0 }) { int u = q * (v == 0 ? 10 : 7); r.boite(u, 1, v, u, 3, v, s.pilier()).bloc(u, 4, v, s.lampe()); }
        r.boite(-1, 0, -9, 1, 0, 2, ROUGE).boite(-5, 0, 3, 5, 0, 7, s.bord());
        // L'arche derrière les marches, ses étendards et la coupe.
        for (int q = -1; q <= 1; q += 2) {
            r.boite(q * 6, 1, 8, q * 7, 9, 8, s.pilier()).boite(q * 6, 1, 7, q * 6, 1, 7, s.lampe()).bloc(q * 7, 10, 8, s.lampe());
            r.marche(q * 5, 9, 8, s.marche(), q < 0 ? Bati.GAUCHE : Bati.DROITE, true);
            for (int u = 3; u <= 5; u += 2) r.boite(q * u, u == 5 ? 6 : 7, 8, q * u, 8, 8, u == 5 ? ROUGE : s.accent());
        }
        r.boite(-6, 10, 8, 6, 10, 8, s.bord()).boite(-5, 9, 8, 5, 9, 8, s.bord()).boite(-2, 11, 8, 2, 11, 8, s.pilier());
        r.boite(-1, 12, 8, 1, 12, 8, OR).bloc(0, 13, 8, OR).boite(-1, 14, 8, 1, 14, 8, OR).boite(-2, 15, 8, 2, 16, 8, OR);
        for (int q = -1; q <= 1; q += 2) r.boite(q * 3, 15, 8, q * 3, 15, 8, OR);
    }

    private static final B ROUGE = B.de(Material.WOOL, 14);

    // ---------- la cérémonie ----------

    void tic() {
        t++;
        int n = places.size() - 1 - (t - DEBUT) / PAS;
        if (t >= DEBUT && (t - DEBUT) % PAS == 0 && n >= 0) monter(n);
        if (t > DEBUT + PAS * (places.size() - 1) && t % 12 == 0 && t < duree() - 30) fusee();
        // Tombé de la scène : il y revient.
        if (t % 5 == 0) { int i = 0; for (Player j : c.presents()) { if (j.getGameMode() != GameMode.SPECTATOR && j.getLocation().getY() < r.y - 4) { j.setFallDistance(0); j.teleport(gradin(i % 10, 10)); } i++; } }
    }

    private void monter(int n) {
        Place p = places.get(n);
        int u0 = COTE[n], haut = MARCHE[n];
        for (int u = u0 - 1; u <= u0 + 1; u++) for (int v = 4; v <= 6; v++) for (int h = 1; h <= haut; h++) { r.bloc(u, h, v, METAL[n]); prevenir(u, h, v); }
        Location l = lieu(u0, haut + 1, 5, true);
        l.getWorld().spigot().playEffect(l.clone().subtract(0, haut / 2.0, 0), Effect.CLOUD, 0, 0, 1.2f, haut / 2f, 1.2f, .02f, 50, 64);
        Player j = p.m.present ? p.m.joueur() : null;
        // Quelqu'un se tenait là où sort la marche.
        for (Player x : c.presents()) if (x != j && x.getGameMode() != GameMode.SPECTATOR && x.getLocation().distance(lieu(u0, 1, 5, true)) < 2.6) x.teleport(gradin(2, 5));
        if (j != null) { j.setVelocity(new org.bukkit.util.Vector()); j.teleport(l); } else remplacer(p, n, l);
        ArmorStand a = c.terrain.monde.spawn(lieu(u0, .55 + haut / 2.0, 3.1, true), ArmorStand.class);
        a.setVisible(false); a.setGravity(false); a.setSmall(true); a.setMarker(true); a.setCustomName(RANG[n] + " §7en §f" + p.temps); a.setCustomNameVisible(true);
        poses.add(a);
        for (Player x : c.presents()) { Texte.titre(x, RANG[n], p.m.equipe.couleur + p.m.nom + " §7en §f" + p.temps, 0, n == 0 ? 60 : PAS + 5, 8); Texte.son(x, n == 0 ? Sound.LEVEL_UP : Sound.NOTE_PLING, 1, n == 0 ? 1 : 1.6f - n * .3f); }
    }

    // Parti avant la fin : un mannequin à sa tête tient sa place.
    private void remplacer(Place p, int n, Location l) {
        ArmorStand a = l.getWorld().spawn(l, ArmorStand.class);
        a.setGravity(false); a.setBasePlate(false); a.setArms(true);
        a.setHelmet(p.tete); a.setChestplate(new ItemStack(TORSE[n]));
        a.setCustomName(p.m.equipe.couleur + p.m.nom); a.setCustomNameVisible(true);
        poses.add(a);
    }

    private void fusee() {
        double a = c.pvp.hasard.nextDouble() * Math.PI * 2;
        Firework f = c.terrain.monde.spawn(lieu(Math.cos(a) * 9, 2, Math.sin(a) * 9, false), Firework.class);
        FireworkMeta m = f.getFireworkMeta();
        m.addEffect(FireworkEffect.builder().with(t % 24 == 0 ? FireworkEffect.Type.BALL_LARGE : FireworkEffect.Type.STAR).withColor(Color.YELLOW, Color.ORANGE).withFade(Color.WHITE).flicker(true).build());
        m.setPower(1);
        f.setFireworkMeta(m);
        poses.add(f);
    }

    // Rien d'autre n'est bâti là : la scène s'enlève en vidant sa place.
    void fermer() {
        for (Entity e : poses) e.remove();
        for (int u = -RAYON; u <= RAYON; u++) for (int v = -RAYON; v <= RAYON; v++) for (int h = -RAYON; h <= HAUT; h++) if (!r.vide(u, h, v)) { r.bloc(u, h, v, Chantier.AIR); prevenir(u, h, v); }
    }
}
