package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import org.bukkit.Effect;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Player;

// Dé à coudre : chacun son tour, on saute du plongeoir dans le bassin, de plus en plus haut. Là où l'on tombe, l'eau devient un bloc
// à sa couleur. Toucher un bloc coûte une vie ; tomber dans un trou d'une seule case en rend une. Le dernier
// en vie gagne.
final class DeACoudre extends Jeu {
    // Les réglages du mode. Durées en tics (20 par seconde).
    static final int VIES = 3;
    static final int TEMPS = 15 * 20;           // pour se lancer
    static final int VOL = 8 * 20;              // pour toucher l'eau ou un bloc, une fois parti
    static final int CONSTAT = 8, PAUSE = 16;   // du choc au retour en tribune, puis avant le suivant
    static final int FOND = 4;                  // profondeur du bassin
    static final int TRIBUNE = Chantier.SOL + 5;   // le plancher où l'on attend
    // Le plongeoir : 25 blocs, puis 10 de plus tous les 3 tours de table, jusqu'à 55.
    static final int ETAGES = 4, MONTEE = 10, TOURS = 3;
    static int planche(int etage) { return Chantier.SOL + 25 + etage * MONTEE; }
    static final int GRADIN = 9;                // la tribune commence à cette distance du centre

    // Le bassin selon le nombre de joueurs : une dizaine de cases chacun. La carte est bâtie avec le plus grand.
    static final double RAYON_MAX = 5.1;
    static double rayon(int joueurs) { return joueurs <= 2 ? 2.9 : joueurs == 3 ? 3.2 : joueurs <= 5 ? 3.7 : joueurs == 6 ? 4.2 : joueurs <= 8 ? 4.5 : RAYON_MAX; }

    private enum Etape { PAUSE, SAUT, CONSTAT }

    private final List<Combat.Combattant> ordre = new ArrayList<>();
    private Combat.Combattant sauteur;
    private Etape etape = Etape.PAUSE;
    private int reste, tour = -1;
    private int tournee, etage;      // tours de table finis ; d'où l'on saute
    private boolean parti;           // il a quitté la planche
    private Location avant;          // où il était au tic d'avant
    private Block touche;            // la case d'eau où il est tombé ; null : raté
    private String rate = "";

    DeACoudre(Combat c) { super(c); ordre.addAll(c.combattants.values()); amenager(); }

    // Les cases en trop deviennent de la margelle.
    private void amenager() {
        double r = rayon(ordre.size());
        int n = (int) RAYON_MAX;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
            double d = Math.sqrt(x * x + z * z);
            if (d > r && d <= RAYON_MAX) colonne(x, z, Material.WOOD, 5);
        }
    }

    private Block surface(int x, int z) { return c.terrain.monde.getBlockAt(c.terrain.ox + x, Chantier.SOL, c.terrain.oz + z); }

    private void colonne(int x, int z, Material m, int data) { for (int k = 0; k < FOND; k++) surface(x, z).getRelative(0, -k, 0).setTypeIdAndData(m.getId(), (byte) data, false); }

    private static boolean eau(Block b) { return b.getType() == Material.STATIONARY_WATER || b.getType() == Material.WATER; }

    // En tribune, face au bassin, de part et d'autre du plongeoir d'en face.
    @Override Location depart(Combat.Combattant m) {
        int n = c.equipes.size();
        double a = Math.toRadians(90 + (m.equipe.n - (n - 1) / 2.0) * Math.min(24, 220.0 / n)), r = GRADIN + 2.2, x = Math.cos(a) * r, z = Math.sin(a) * r;
        return new Location(c.terrain.monde, c.terrain.ox + x + .5, TRIBUNE + 1, c.terrain.oz + z + .5, (float) Math.toDegrees(Math.atan2(x, -z)), 25);
    }

    @Override void commencer() {
        amenager();
        for (Combat.Combattant m : ordre) m.vies = c.mode.vies;   // un défi peut avoir plusieurs manches
        Collections.shuffle(ordre, c.pvp.hasard);
        tour = -1; tournee = etage = 0; sauteur = null; etape = Etape.PAUSE; reste = PAUSE;
    }

    // ---------- pendant la partie ----------

    @Override void tic() {
        surveiller();
        if (etape == Etape.PAUSE) { if (--reste <= 0) suivant(); return; }
        Player j = sauteur.joueur();
        // Parti pendant son tour. Déjà dans l'eau, son bloc reste.
        if (j == null || c.actif(j) != sauteur) { if (touche != null) poser(); pause(); return; }
        if (etape == Etape.CONSTAT) { if (--reste <= 0) conclure(j); return; }
        sauter(j);
    }

    // Personne d'autre que le sauteur ne quitte la tribune.
    private void surveiller() {
        for (Combat.Combattant m : ordre) {
            Player j = m.joueur();
            if (m == sauteur || j == null || c.actif(j) != m) continue;
            Location l = j.getLocation();
            double d = Math.hypot(c.terrain.x(l) - .5, c.terrain.z(l) - .5);
            if (l.getY() < TRIBUNE + .5 || d < GRADIN - 1 || d > GRADIN + 7) j.teleport(depart(m));
        }
    }

    private Combat.Combattant apres(int t) {
        for (int k = 1; k <= ordre.size(); k++) { Combat.Combattant m = ordre.get((t + k) % ordre.size()); if (m.present && m.vivant) return m; }
        return null;
    }

    private void suivant() {
        if (!resteDeLeau()) { departager(); return; }
        sauteur = apres(tour);
        if (sauteur == null) return;
        int n = ordre.indexOf(sauteur);
        if (n <= tour) tournee++;
        tour = n;
        if (Math.min(ETAGES - 1, tournee / TOURS) > etage) monter();
        Player j = sauteur.joueur();
        if (j == null) return;
        etape = Etape.SAUT; reste = TEMPS; parti = false; touche = null;
        j.setFallDistance(0);
        j.teleport(avant = new Location(c.terrain.monde, c.terrain.ox + .5, planche(etage) + 1, c.terrain.oz - 6.5, 0, 40));
        Texte.titre(j, "§aÀ toi !", "", 0, 20, 8);
        Texte.son(j, Sound.NOTE_PLING, 1, 1.6f);
        Combat.Combattant prochain = apres(tour);
        for (Player p : c.presents()) if (p != j) Texte.barre(p, sauteur.equipe.couleur + sauteur.nom + " §7saute" + (c.membre(p) == prochain ? " §8· §fprépare-toi" : ""));
    }

    // Seule la planche d'où l'on saute est sortie : les autres gêneraient la chute.
    private void monter() {
        etage++;
        for (int x = -1; x <= 1; x++) for (int z = -6; z <= -4; z++) {
            Block b = c.terrain.monde.getBlockAt(c.terrain.ox + x, planche(etage - 1), c.terrain.oz + z), haut = b.getRelative(0, MONTEE, 0);
            haut.setTypeIdAndData(b.getTypeId(), b.getData(), false);
            b.setType(Material.AIR);
        }
        c.annoncer("§b§lLE PLONGEOIR MONTE §8» §f" + (planche(etage) - Chantier.SOL) + " blocs");
        c.son(Sound.PISTON_EXTEND, .8f);
    }

    private void sauter(Player j) {
        reste--;
        if (!parti) {
            j.setLevel((reste + 19) / 20); j.setExp(Math.max(0, reste / (float) TEMPS));
            if (reste <= 100 && reste % 20 == 0 && reste > 0) Texte.son(j, Sound.CLICK, 1, 1.4f);
        }
        Location l = j.getLocation(), a = avant;
        avant = l;
        double haut = Chantier.SOL + 1;
        if (!parti && l.getY() < planche(etage) + .5) { parti = true; reste = VOL; j.setLevel(0); j.setExp(0); }
        if (l.getY() < haut - .05) {
            // La case, là où il a passé la surface : le temps d'un tic, il a pu glisser d'un bloc sous l'eau.
            double t = a.getY() > haut ? (a.getY() - haut) / (a.getY() - l.getY()) : 1;
            Block b = case_(a.getX() + (l.getX() - a.getX()) * t, a.getZ() + (l.getZ() - a.getZ()) * t);
            if (b == null) b = case_(l.getX(), l.getZ());
            if (b != null) { touche = b; c.terrain.monde.playSound(l, Sound.SPLASH, 1, 1); c.terrain.monde.spigot().playEffect(l, Effect.SPLASH, 0, 0, .4f, .3f, .4f, .1f, 40, 48); }
            else rate = " §7a raté l'eau";
            constater();
        }
        else if (parti && pose(j, l)) {
            rate = Math.hypot(c.terrain.x(l) - .5, c.terrain.z(l) - .5) <= rayon(ordre.size()) + .5 && l.getY() < haut + .5 ? " §7a touché un bloc" : " §7a raté l'eau";
            c.terrain.monde.playSound(l, Sound.FALL_BIG, 1, .8f);
            constater();
        }
        else if (reste <= 0) { rate = parti ? " §7a raté l'eau" : " §7n'a pas sauté"; constater(); }
    }

    private void constater() { etape = Etape.CONSTAT; reste = CONSTAT; }

    // La case d'eau libre en ce point, ou null.
    private Block case_(double x, double z) { Block b = c.terrain.monde.getBlockAt((int) Math.floor(x), Chantier.SOL, (int) Math.floor(z)); return eau(b) ? b : null; }

    // Arrêté sur quelque chose. Un seul coin du corps sur un bloc suffit, comme dans le jeu.
    private boolean pose(Player j, Location l) {
        if (((org.bukkit.entity.Entity) j).isOnGround()) return true;
        if (l.getY() - Math.floor(l.getY()) > .02) return false;
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2)
            if (c.terrain.monde.getBlockAt((int) Math.floor(l.getX() + a * .299), (int) Math.floor(l.getY()) - 1, (int) Math.floor(l.getZ() + b * .299)).getType().isSolid()) return true;
        return false;
    }

    private void conclure(Player j) {
        if (touche == null) { c.mourir(sauteur, j, true); pause(); return; }
        boolean de = seule(touche);
        // Revenu en tribune avant que le bloc n'apparaisse : il ne se retrouve pas dedans.
        c.placer(sauteur, j, false);
        Location l = touche.getLocation().add(.5, 1.2, .5);
        poser();
        if (de) {
            sauteur.vies++; sauteur.buts++;
            c.annoncer("§6§lDÉ À COUDRE §8» " + sauteur.equipe.couleur + sauteur.nom + " §7gagne une vie (" + sauteur.vies + " vie" + Texte.s(sauteur.vies) + ")");
            Texte.titre(j, "§6§lDé à coudre", "§a+1 vie", 0, 35, 10);
            c.son(Sound.LEVEL_UP, 1.2f);
            c.terrain.monde.spigot().playEffect(l, Effect.FIREWORKS_SPARK, 0, 0, .3f, .8f, .3f, .15f, 60, 64);
        }
        else c.terrain.monde.playSound(l, Sound.DIG_WOOL, 1, 1);
        pause();
    }

    private void pause() { etape = Etape.PAUSE; reste = PAUSE; sauteur = null; touche = null; }

    // Fermée de ses quatre côtés, par des blocs ou par le bord.
    private static boolean seule(Block b) { return !eau(b.getRelative(1, 0, 0)) && !eau(b.getRelative(-1, 0, 0)) && !eau(b.getRelative(0, 0, 1)) && !eau(b.getRelative(0, 0, -1)); }

    private void poser() { colonne(touche.getX() - c.terrain.ox, touche.getZ() - c.terrain.oz, Material.WOOL, sauteur.equipe.teinture.getWoolData()); }

    private boolean resteDeLeau() {
        int n = (int) RAYON_MAX;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) if (eau(surface(x, z))) return true;
        return false;
    }

    // Plus une goutte, ou trop long : celui à qui il reste le plus de vies.
    private void departager() {
        Combat.Combattant premier = null; boolean egaux = false;
        for (Combat.Combattant m : ordre) if (m.present && m.vivant) { if (premier == null || m.vies > premier.vies) { premier = m; egaux = false; } else if (m.vies == premier.vies) egaux = true; }
        for (Combat.Combattant m : ordre) if (m.present && m.vivant) m.equipe.rang = 1 + (int) ordre.stream().filter(x -> x.present && x.vivant && x.vies > m.vies).count();
        c.finir(egaux || premier == null ? null : premier.equipe);
    }

    @Override void tempsEcoule() { departager(); }

    // Une chute hors de son tour (tombé de la tribune malgré tout) ne coûte rien.
    @Override boolean revient(Combat.Combattant m) { return m != sauteur || --m.vies > 0; }

    @Override String chute(Combat.Combattant m) { return m == sauteur ? rate : super.chute(m); }

    @Override List<String> lignes(Combat.Combattant moi) {
        List<String> l = new ArrayList<>();
        for (Combat.Combattant m : ordre) {
            boolean vit = m.present && m.vivant;
            l.add((m == sauteur ? "§f» " : "") + (vit ? m.equipe.couleur + m.nom + " §c" + (m.vies <= 4 ? "❤".repeat(Math.max(0, m.vies)) : "❤ " + m.vies) : "§8§m" + m.nom));
        }
        // Quinze lignes au plus en 1.8, et l'en-tête d'un spectateur en prend plus.
        return moi == null && l.size() > 8 ? l.subList(0, 8) : l;
    }
}
