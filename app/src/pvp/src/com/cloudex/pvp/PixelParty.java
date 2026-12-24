package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.Block;
import net.minecraft.server.v1_8_R3.BlockPosition;
import net.minecraft.server.v1_8_R3.ChunkSection;
import net.minecraft.server.v1_8_R3.WorldServer;
import org.bukkit.ChatColor;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.Player;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.inventory.ItemStack;

// Le Pixel Party d'Hypixel, mode normal : une couleur est annoncée, on court dessus, le reste du sol disparaît, de plus
// en plus vite. Le dernier gagne ; ceux qui tombent ensemble en dernier, ou qui tiennent les 25 manches, sont à égalité.
final class PixelParty extends Jeu {
    // Relevés sur Hypixel : 25 manches, de 4,5 s à 0,5 s, un quart de seconde à la fois. Les deux attentes y sont « de
    // quelques secondes », sans chiffre.
    static final int MANCHES = 25;
    static final double DEBUT = 4.5, PAS = .25, FIN = .5;
    static final int REGARDER = 3000, CHUTE = 2000;    // ms : le sol sans couleur annoncée ; le vide avant le sol suivant
    // Hypixel ne dit pas quand le temps baisse, et y joue à 10 au moins. À trois ou quatre, sa cadence apparente laisse
    // 80 s sans que personne tombe : on baisse à chaque manche jusqu'à VITE, puis une manche sur deux (0,5 s à la 25e).
    static final double VITE = 2.5;
    static final int COTE_MAX = 49, GALERIE = 28;      // la galerie commence à cette distance du centre
    static final String[] NOMS = { "BLANC", "ORANGE", "MAGENTA", "BLEU CLAIR", "JAUNE", "VERT CLAIR", "ROSE", "GRIS", "GRIS CLAIR", "CYAN", "VIOLET", "BLEU", "MARRON", "VERT", "ROUGE", "NOIR" };
    private static final String[] COULEURS = { "§f", "§6", "§d", "§b", "§e", "§a", "§d", "§7", "§7", "§3", "§5", "§9", "§6", "§2", "§c", "§8" };

    static final Set<UUID> SANS_MUSIQUE = new HashSet<>();

    enum Etape { REGARDER, COURIR, CHUTE }

    final Motifs motifs;
    final int cote, demi;                 // le sol va de -demi à demi
    int[][] sol;                          // couleurs du sol, sans ce qui est tombé
    List<Integer> annoncables = List.of();
    Etape etape;
    int manche, couleur = Motifs.VIDE;
    private boolean pret;                 // le sol de départ est posé
    private long debut, duree;            // de l'étape, en ms : en temps réel, sinon une saccade du serveur mange le temps pour courir
    private int pas;                      // de la musique
    private String ex = "";               // à égalité
    private final BonusPixel bonus;

    PixelParty(Combat c) {
        super(c);
        int n = c.combattants.size();
        cote = n <= 4 ? 37 : n <= 8 ? 43 : COTE_MAX;    // plus petit à peu : on se voit, et les taches de chaque couleur sont plus rares
        demi = cote / 2;
        motifs = new Motifs(c.pvp.hasard);
        bonus = new BonusPixel(this);
    }

    // Secondes pour courir, à cette manche.
    static double temps(int manche) {
        int vives = (int) Math.round((DEBUT - VITE) / PAS), m = manche - 1;
        return m <= vives ? DEBUT - PAS * m : Math.max(FIN, VITE - PAS * ((m - vives) / 2));
    }

    // La taille des taches : à une demi-seconde, il en faut de toutes petites.
    static double grain(double temps) { return 2 + temps * 1.2; }

    // ---------- le sol ----------

    // Droit dans le tronçon, sans refaire la lumière : 2401 blocs changent d'un coup, à chaque manche.
    void bloc(int x, int y, int z, Material m, int data) {
        WorldServer w = Monde.nms(c.terrain.monde);
        int bx = c.terrain.ox + x, bz = c.terrain.oz + z;
        ChunkSection s = w.chunkProviderServer.getChunkAt(bx >> 4, bz >> 4).getSections()[y >> 4];
        if (s == null) return;
        s.setType(bx & 15, y & 15, bz & 15, Block.getById(m.getId()).fromLegacyData(data));
        w.getPlayerChunkMap().flagDirty(new BlockPosition(bx, y, bz));
    }

    boolean dansLeSol(int x, int z) { return Math.abs(x) <= demi && Math.abs(z) <= demi; }

    int en(int x, int z) { return dansLeSol(x, z) ? sol[x + demi][z + demi] : Motifs.VIDE; }

    void peindre(int x, int z, int t) {
        if (!dansLeSol(x, z) || en(x, z) == t) return;
        sol[x + demi][z + demi] = t;
        if (t == Motifs.VIDE) bloc(x, Chantier.SOL, z, Material.AIR, 0); else bloc(x, Chantier.SOL, z, Material.WOOL, t);
    }

    // Retourné : les dessins ont le haut du côté de la scène.
    void etaler(int[][] s) {
        if (sol == null) { sol = new int[cote][cote]; for (int[] l : sol) java.util.Arrays.fill(l, Motifs.VIDE); }
        for (int x = -demi; x <= demi; x++) for (int z = -demi; z <= demi; z++) peindre(x, z, s[demi - x][demi - z]);
    }

    int auHasard() { return annoncables.isEmpty() ? 0 : annoncables.get(c.pvp.hasard.nextInt(annoncables.size())); }

    // Le terrain, remis à neuf entre deux manches d'un défi, n'a pas de sol.
    @Override Location depart(Combat.Combattant m) {
        if (!pret) { pret = true; sol = null; bonus.vider(); bonus.reprendre(); etaler(Motifs.entree(cote)); ecrans(Motifs.VIDE); }
        return cercle(m);
    }

    private Location cercle(Combat.Combattant m) { return c.terrain.carte.cercle(c.terrain.monde, c.terrain.ox, c.terrain.oz, m.equipe.n, c.equipes.size()); }

    private void ecrans(int t) { for (int[] p : DecorsBal.ecrans()) bloc(p[0], p[1], p[2], Material.WOOL, t == Motifs.VIDE ? 15 : t); }

    // ---------- déroulement ----------

    @Override void commencer() { manche = 0; pas = 0; ex = ""; suivante(); }

    private void passer(Etape e, double ms) { etape = e; debut = System.nanoTime(); duree = (long) ms; }

    private long reste() { return Math.max(0, duree - (System.nanoTime() - debut) / 1_000_000); }

    private void suivante() {
        manche++;
        couleur = Motifs.VIDE;
        bonus.vider();
        etaler(motifs.tirer(cote, grain(temps(manche))));
        annoncables = Motifs.couleurs(sol);
        ecrans(couleur);
        passer(Etape.REGARDER, REGARDER);
        bonus.semer(manche);
        for (Combat.Combattant m : c.combattants.values()) { Player j = m.joueur(); if (j != null && c.actif(j) == m) habiller(m, j); }
    }

    @Override void tic() {
        musique();
        List<Combat.Combattant> l = vivants();
        for (Combat.Combattant m : l) {
            Player j = m.joueur();
            Location p = j.getLocation();
            if (Math.max(Math.abs(c.terrain.x(p) - .5), Math.abs(c.terrain.z(p) - .5)) > GALERIE) c.mourir(m, j, true);
            if (c.etat != Combat.Etat.COURS) return;
        }
        long reste = reste();
        if (etape == Etape.COURIR) compter(l, reste);
        bonus.tic(l);
        if (c.etat != Combat.Etat.COURS || reste > 0) return;
        switch (etape) {
            case REGARDER -> annoncer();
            case COURIR -> tomber();
            case CHUTE -> trier();
        }
    }

    private List<Combat.Combattant> vivants() {
        List<Combat.Combattant> l = new ArrayList<>();
        for (Combat.Combattant m : c.combattants.values()) { Player j = m.joueur(); if (j != null && c.actif(j) == m) l.add(m); }
        return l;
    }

    private void annoncer() {
        couleur = auHasard();
        passer(Etape.COURIR, temps(manche) * 1000);
        ecrans(couleur);
        for (Combat.Combattant m : vivants()) habiller(m, m.joueur());
        for (Player j : c.presents()) { Texte.titre(j, "", COULEURS[couleur] + "§l" + NOMS[couleur], 0, 16, 6); Texte.son(j, Sound.NOTE_PLING, 1, 1.6f); }
    }

    private void compter(List<Combat.Combattant> l, long reste) {
        boolean top = c.pvp.tic % 10 == 0;
        int plein = (int) Math.ceil(10.0 * reste / duree);
        for (Combat.Combattant m : l) {
            Player j = m.joueur();
            j.setExp(Math.min(1, reste / (float) duree)); j.setLevel((int) ((reste + 999) / 1000));
            if (c.pvp.tic % 2 == 0) Texte.barre(j, COULEURS[couleur] + "§l" + NOMS[couleur] + " §r" + COULEURS[couleur] + "█".repeat(plein) + "§8" + "█".repeat(10 - plein));
            if (top) Texte.son(j, Sound.NOTE_STICKS, 1, (float) (2 - reste / (double) duree));
        }
    }

    private void tomber() {
        passer(Etape.CHUTE, CHUTE);
        bonus.degager();
        for (int x = -demi; x <= demi; x++) for (int z = -demi; z <= demi; z++) if (en(x, z) != couleur) peindre(x, z, Motifs.VIDE);
        bonus.porter(vivants());
        c.son(Sound.ENDERDRAGON_WINGS, .8f);
        for (Combat.Combattant m : vivants()) { m.joueur().setExp(0); m.joueur().setLevel(0); }
    }

    // Le sol va revenir : qui est dessous est tombé.
    private void trier() {
        for (Combat.Combattant m : vivants()) if (m.joueur().getLocation().getY() < Chantier.SOL + .6) c.mourir(m, m.joueur(), true);
        List<Combat.Equipe> restent = c.equipes.stream().filter(Combat.Equipe::enVie).toList();
        for (Combat.Equipe e : restent) for (Combat.Combattant m : e.membres) m.buts++;
        if (restent.size() == 1) { classer(2); gagner(restent.get(0)); }
        else if (restent.isEmpty() || manche >= MANCHES) egalite(restent);
        else { classer(restent.size() + 1); suivante(); }
    }

    // Tombés à la même manche, ils ont la même place.
    private List<Combat.Equipe> classer(int rang) {
        List<Combat.Equipe> l = c.equipes.stream().filter(e -> e.rang == 0 && !e.enVie()).toList();
        for (Combat.Equipe e : l) e.rang = rang;
        return l;
    }

    private void gagner(Combat.Equipe e) { reposer(); c.manche(e, null); }

    // De quoi tenir debout jusqu'à la suite.
    private void reposer() { pret = false; bonus.vider(); etaler(Motifs.fin(cote)); ecrans(Motifs.VIDE); }

    private void egalite(List<Combat.Equipe> restent) {
        List<Combat.Equipe> l = restent.isEmpty() ? classer(1).stream().filter(Combat.Equipe::presente).toList() : restent;
        if (!restent.isEmpty()) { classer(restent.size() + 1); for (Combat.Equipe e : restent) e.rang = 1; }
        List<String> noms = l.stream().map(e -> e.nom).toList();
        ex = "§f" + (noms.size() < 2 ? String.join("", noms) : String.join("§7, §f", noms.subList(0, noms.size() - 1)) + " §7et §f" + noms.get(noms.size() - 1));
        reposer();
        if (c.points == 1) { c.finir(null); return; }
        // Un défi en plusieurs manches : celle-ci ne rapporte rien et se rejoue.
        ex = "";
        c.annoncer(Texte.PREFIXE + "§eÉgalité §8· §7la manche se rejoue");
        c.etat = Combat.Etat.ENTRE; c.reste = 30;
    }

    // ---------- chutes et départs ----------

    // Rien ne se décide avant la fin de la chute : un autre est peut-être en train de tomber aussi.
    @Override boolean eliminer(Combat.Combattant m, Player j) {
        bonus.oublier(m);
        Texte.son(j, Sound.HURT_FLESH, 1, 1);
        Texte.titre(j, "§cÉliminé", "§7Manche §f" + manche, 0, 30, 10);
        c.fantome(j, true);
        // Tombé d'un sol entier : pas de chute à attendre s'il n'en reste qu'un.
        if (etape != Etape.CHUTE) conclure();
        return true;
    }

    // Pendant la chute, c'est trier() qui classe et qui conclut, là aussi. Plus qu'un présent : la partie finit tout de suite.
    @Override boolean partir(Combat.Combattant m, Player j) {
        if (c.etat != Combat.Etat.COURS || etape != Etape.CHUTE || c.equipes.stream().filter(Combat.Equipe::presente).count() < 2) return false;
        bonus.oublier(m);
        if (m.abandon) m.equipe.rang = (int) c.equipes.stream().filter(Combat.Equipe::enVie).count() + 1;
        return true;
    }

    @Override void parti(Combat.Combattant m) { bonus.oublier(m); conclure(); }

    private void conclure() {
        List<Combat.Equipe> l = c.equipes.stream().filter(Combat.Equipe::enVie).toList();
        if (l.size() > 1 || c.etat != Combat.Etat.COURS) return;
        if (l.isEmpty()) egalite(l); else { classer(2); gagner(l.get(0)); }
    }

    @Override String chute(Combat.Combattant m) { return etape == Etape.CHUTE ? " §7n'avait pas la bonne couleur §8(" + COULEURS[couleur] + NOMS[couleur].toLowerCase() + "§8)" : " §7est tombé"; }

    @Override void finir() {
        reposer();
        // Rattrapé en l'air sous le sol : on le remet dessus.
        for (Combat.Combattant m : vivants()) { Player j = m.joueur(); j.setExp(0); j.setLevel(0); if (j.getLocation().getY() < Chantier.SOL + 1) j.teleport(cercle(m)); }
    }

    // Vidé ici, d'un coup : la remise à neuf referait la lumière bloc par bloc.
    @Override void fermer() { bonus.vider(); if (sol != null) for (int x = -demi; x <= demi; x++) for (int z = -demi; z <= demi; z++) peindre(x, z, Motifs.VIDE); }

    @Override String fin() { return ex.isEmpty() ? null : ex; }

    // ---------- ce qu'on a en main ----------

    @Override void equiper(Combat.Combattant m, Player j) { habiller(m, j); }

    // Les bonus d'abord, la couleur dans le reste de la barre, la musique au bout.
    void habiller(Combat.Combattant m, Player j) {
        List<ItemStack> l = bonus.objets(m);
        ItemStack laine = couleur == Motifs.VIDE ? null : Texte.nomme(new ItemStack(Material.WOOL, 1, (short) couleur), COULEURS[couleur] + "§l" + NOMS[couleur]);
        for (int k = 0; k < 8; k++) j.getInventory().setItem(k, k < l.size() ? l.get(k) : laine);
        boolean oui = !SANS_MUSIQUE.contains(j.getUniqueId());
        j.getInventory().setItem(8, Texte.nomme(new ItemStack(Material.JUKEBOX), oui ? "§aMusique" : "§7Musique coupée", "§7Clic droit : " + (oui ? "la couper" : "la remettre")));
        j.updateInventory();
    }

    @Override boolean clic(PlayerInteractEvent e, Combat.Combattant m) {
        Player j = e.getPlayer();
        if (!e.getAction().name().startsWith("RIGHT")) return false;
        if (e.getClickedBlock() != null && e.getClickedBlock().getType() == Material.BEACON) { e.setCancelled(true); bonus.prendre(m, j, e.getClickedBlock()); return true; }
        if (e.getItem() == null) return false;
        if (e.getItem().getType() == Material.JUKEBOX) {
            e.setCancelled(true);
            if (!SANS_MUSIQUE.remove(j.getUniqueId())) SANS_MUSIQUE.add(j.getUniqueId());
            habiller(m, j);
            return true;
        }
        return bonus.clic(e, m, j);
    }

    @Override boolean rendrePerle(Combat.Combattant m, Player j) { bonus.rendrePerle(m, j); return true; }

    @Override void bras(Combat.Combattant m, Player j) {
        org.bukkit.block.Block b = j.getTargetBlock((Set<Material>) null, 5);
        if (b != null && b.getType() == Material.BEACON) bonus.prendre(m, j, b);
    }

    // ---------- musique ----------

    // Un air à nous, en croches, joué par le bloc musical ; -1 : silence. 12 : la note du milieu, 25 en tout.
    private static final int[] AIR = {
        15, -1, 18, 22, -1, 18, 20, 18, 18, -1, 15, 11, -1, 15, 18, 20, 22, -1, 22, 20, 18, -1, 18, 13, 17, -1, 20, 17, -1, 13, 17, 20,
        15, 18, 22, 18, 15, 18, 22, 18, 11, 15, 18, 15, 11, 15, 18, 20, 22, 20, 18, 13, 18, 20, 22, -1, 20, -1, 17, -1, 20, 22, 20, 17 };
    private static final int[] BASSE = { 3, 11, 6, 13 };

    // Elle se tait quand le sol tombe, comme sur Hypixel.
    private void musique() {
        if (etape == Etape.CHUTE || c.pvp.tic % 2 != 0) return;
        int p = pas++, temps = p % 16;
        if (temps % 8 == 0) note(Sound.NOTE_BASS_DRUM, 12, .7f);
        if (temps % 8 == 4) { note(Sound.NOTE_SNARE_DRUM, 12, .35f); note(Sound.NOTE_BASS_DRUM, 12, .7f); }
        if (temps % 4 == 2) { note(Sound.NOTE_STICKS, 18, .25f); note(Sound.NOTE_BASS, BASSE[p / 16 % 4], .7f); }
        if (p % 2 == 0) note(Sound.NOTE_PIANO, AIR[p / 2 % AIR.length], .55f);
    }

    private void note(Sound s, int n, float volume) {
        if (n < 0) return;
        for (Player j : c.presents()) if (!SANS_MUSIQUE.contains(j.getUniqueId())) Texte.son(j, s, volume, (float) Math.pow(2, (n - 12) / 12.0));
    }

    // ---------- ce qu'on voit ----------

    @Override ChatColor couleur(Combat.Combattant m) { return m.vivant ? ChatColor.GREEN : ChatColor.GRAY; }

    @Override String bilan(Combat.Combattant m) { return "Manches passées §f" + m.buts; }

    @Override List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        l.add("§7Restants §f" + c.equipes.stream().filter(Combat.Equipe::enVie).count() + "§7/" + c.equipes.size());
        if (manche > 0) l.add("§7Manche §f" + manche + "§7/" + MANCHES);
        if (manche > 0) l.add("§7Temps §f" + String.format(java.util.Locale.FRANCE, "%.2f s", temps(manche)));
        if (couleur != Motifs.VIDE) l.add("§7Couleur " + COULEURS[couleur] + NOMS[couleur].toLowerCase());
        if (c.points > 1 && m != null) l.add("§7Gagnées §f" + m.equipe.points + "§7/" + c.points);
        return l;
    }
}
