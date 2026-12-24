package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collection;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import org.bukkit.Bukkit;
import org.bukkit.ChatColor;
import org.bukkit.DyeColor;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemStack;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;

// Un combat : ses équipes, ses manches, ses spectateurs, du décompte au retour au lobby. « libre » : le
// combat permanent où l'on entre et sort quand on veut.
final class Combat {
    enum Etat { DECOMPTE, COURS, ENTRE, FINI }

    static final class Equipe {
        final int n; final String nom; final ChatColor couleur; final DyeColor teinture;
        final List<Combattant> membres = new ArrayList<>();
        int points; boolean lit = true;
        int rang;                        // place dans la manche, 1 : gagnante ; 0 : encore en jeu
        Equipe(int n, String nom, ChatColor c, DyeColor t) { this.n = n; this.nom = nom; couleur = c; teinture = t; }
        // En vie, ou en train de revenir.
        boolean enVie() { return membres.stream().anyMatch(m -> m.present && (m.vivant || m.retour >= 0)); }
        boolean presente() { return membres.stream().anyMatch(m -> m.present); }
        String noms() { StringBuilder s = new StringBuilder(); for (Combattant m : membres) s.append(s.length() == 0 ? "" : ", ").append(m.nom); return s.toString(); }
        // À l'écran, trois noms ne tiennent plus.
        String court() { return membres.size() < 3 ? noms() : "Équipe " + nom.toLowerCase(); }
    }

    static final class Combattant {
        final UUID id; final String nom; Equipe equipe;
        boolean vivant = true, present = true, abandon;   // abandon : parti avant d'être éliminé
        long tenu = -1;                  // secondes de la manche avant d'être éliminé, -1 : pas éliminé
        boolean rentre;                  // au lobby avant la fin, sans se déconnecter
        final long entree = System.currentTimeMillis();
        int eloAvant, eloApres, globalAvant, globalApres;
        long pings; int releves;         // ping relevé chaque seconde de combat, pour le journal
        int coups, serie, meilleureSerie, critiques, soins, soinsRates, tues, morts, vies, buts;
        int retour = -1;                 // tic où il réapparaît
        long perle;                      // fin de l'attente de la perle (ms)
        int fleche = -1;                 // tic où sa flèche revient (Bridge)
        UUID dernier; long dernierCoup;  // dernier à l'avoir touché
        ItemStack[] sac, armure; double sante; Collection<PotionEffect> effets = List.of();
        Location place;                  // où il a commencé la manche
        Combattant(UUID id, String nom, Equipe e) { this.id = id; this.nom = nom; equipe = e; }
        Player joueur() { return Bukkit.getPlayer(id); }
    }

    static final ChatColor[] COULEURS = { ChatColor.RED, ChatColor.BLUE, ChatColor.GREEN, ChatColor.YELLOW, ChatColor.AQUA, ChatColor.LIGHT_PURPLE, ChatColor.GOLD, ChatColor.WHITE, ChatColor.DARK_GREEN, ChatColor.DARK_AQUA, ChatColor.DARK_GRAY };
    static final DyeColor[] TEINTURES = { DyeColor.RED, DyeColor.BLUE, DyeColor.LIME, DyeColor.YELLOW, DyeColor.LIGHT_BLUE, DyeColor.MAGENTA, DyeColor.ORANGE, DyeColor.WHITE, DyeColor.GREEN, DyeColor.CYAN, DyeColor.GRAY };

    static final String[] NOMS = { "Rouge", "Bleu", "Vert", "Jaune", "Cyan", "Rose", "Orange", "Blanc", "Sapin", "Turquoise", "Gris" };

    static int numero;
    final int id = ++numero;
    final Pvp pvp;
    final Mode mode;
    final Terrain terrain;
    final Jeu jeu;
    final List<Equipe> equipes = new ArrayList<>();
    final Map<UUID, Combattant> combattants = new LinkedHashMap<>();
    final Set<UUID> spectateurs = new HashSet<>();
    final Set<Long> poses = new HashSet<>();
    final boolean classe, libre, chacun;       // chacun : chacun pour soi
    boolean file;                              // trouvé par la file
    boolean groupe;                            // des camps formés par un groupe ou un défi, pas par une salle d'attente
    int points;
    Etat etat = Etat.DECOMPTE;
    int reste;                                 // tics avant la suite (décompte, entre deux manches, fin)
    final long cree = System.currentTimeMillis();
    long debut, debutManche;
    int manche = 1;
    Equipe gagnante;

    // equipes : les joueurs de chaque camp. Chacun pour soi : le mode le dit pour une partie à plusieurs,
    // sinon c'est quand il y a plus de deux camps.
    Combat(Pvp pvp, Mode mode, Terrain terrain, List<List<Player>> camps, boolean classe, int points, boolean libre) {
        this.pvp = pvp; this.mode = mode; this.terrain = terrain; this.classe = classe && !mode.partie(); this.libre = libre; this.points = points > 0 && mode.roles == null ? points : mode.points;
        chacun = libre || (mode.partie() ? mode.parEquipe == 1 && camps.stream().allMatch(l -> l.size() == 1) : camps.size() > 2);
        terrain.prendre();
        int n = 0;
        for (List<Player> c : camps) {
            int k = mode.teinte(n) % COULEURS.length;
            Equipe e = new Equipe(n, chacun ? c.get(0).getName() : mode.camps != null ? mode.camps[n] : NOMS[k], COULEURS[k], TEINTURES[k]);
            for (Player j : c) { Combattant m = new Combattant(j.getUniqueId(), j.getName(), e); e.membres.add(m); combattants.put(j.getUniqueId(), m); }
            equipes.add(e);
            n++;
        }
        jeu = mode.jeu.apply(this);
    }

    Combattant membre(Player j) { return combattants.get(j.getUniqueId()); }

    Combattant actif(Player j) { Combattant m = membre(j); return m != null && m.present && m.vivant ? m : null; }

    List<Player> presents() {
        List<Player> l = new ArrayList<>();
        for (Combattant m : combattants.values()) if (m.present && m.joueur() != null) l.add(m.joueur());
        for (UUID u : spectateurs) if (Bukkit.getPlayer(u) != null) l.add(Bukkit.getPlayer(u));
        return l;
    }

    void annoncer(String t) { for (Player j : presents()) j.sendMessage(t); }

    void son(Sound s, float hauteur) { for (Player j : presents()) Texte.son(j, s, 1, hauteur); }

    // ---------- déroulement ----------

    void commencer() {
        for (Combattant m : combattants.values()) { m.vies = mode.vies; Player j = m.joueur(); if (j != null) pvp.combats.put(m.id, this); }
        if (!libre) for (Combattant m : combattants.values()) {
            Player j = m.joueur();
            if (j == null) continue;
            StringBuilder b = new StringBuilder();
            for (Equipe e : equipes) if (e != m.equipe) b.append(b.length() == 0 ? "" : "§7, ").append(e.couleur).append(e.noms());
            j.sendMessage(Texte.PREFIXE + "§b" + mode.nom + " §7contre " + (chacun && equipes.size() > 2 ? "§f" + (equipes.size() - 1) + " joueurs" : equipes.size() > 2 ? "§f" + (equipes.size() - 1) + " équipes" : b) + " §7sur §f" + terrain.carte.nom);
        }
        manche(5);
    }

    void manche(int secondes) {
        for (Combattant m : combattants.values()) {
            if (!m.present) continue;
            m.vivant = true; m.retour = -1; m.tenu = -1; m.equipe.rang = 0; m.dernier = null; m.serie = 0; m.perle = 0; m.fleche = -1;
            Player j = m.joueur();
            if (j != null) placer(m, j, true);
        }
        etat = Etat.DECOMPTE;
        reste = libre ? 0 : secondes * 20;
        montrer();
    }

    // Après une téléportation, la 1.8 oublie parfois d'afficher un joueur : on les remontre un peu après.
    void montrer() {
        Bukkit.getScheduler().runTaskLater(pvp, () -> {
            List<Player> l = presents();
            for (Player a : l) for (Player b : l) if (a != b && a.canSee(b)) { a.hidePlayer(b); a.showPlayer(b); }
        }, 6);
    }

    Location depart(Combattant m) {
        if (libre) return terrain.carte.cercle(terrain.monde, terrain.ox, terrain.oz, pvp.hasard.nextInt(12), 12);
        int rang = m.equipe.membres.indexOf(m), combien = m.equipe.membres.size();
        if (terrain.carte.departs != null) return terrain.carte.departs.en(terrain.monde, terrain.ox, terrain.oz, m.equipe.n, equipes.size(), rang, combien);
        if (chacun || equipes.size() > 2) return terrain.carte.cercle(terrain.monde, terrain.ox, terrain.oz, m.equipe.n, equipes.size(), rang, combien);
        return terrain.carte.depart(terrain.monde, terrain.ox, terrain.oz, m.equipe.n, rang, combien);
    }

    void placer(Combattant m, Player j, boolean fige) {
        pvp.neuf(j);
        j.setGameMode(mode.construire ? GameMode.SURVIVAL : GameMode.ADVENTURE);
        j.setMaximumNoDamageTicks(mode.invulnerable);
        j.setMaxHealth(mode.vieMax); j.setHealth(mode.vieMax);
        j.teleport(m.place = jeu.depart(m));
        equiper(m, j);
        if (fige && mode.figer && !libre) figer(j, true);
        pvp.suivi(j);
    }

    void equiper(Combattant m, Player j) {
        ItemStack[] k = pvp.fiche(j).disposer(mode, mode.kit.pour(m.equipe.teinture));
        ItemStack[] sac = new ItemStack[36], armure = new ItemStack[4];
        System.arraycopy(k, 0, sac, 0, 36); System.arraycopy(k, 36, armure, 0, 4);
        j.getInventory().setContents(sac);
        j.getInventory().setArmorContents(armure);
        for (PotionEffect e : mode.effets) j.addPotionEffect(e, true);
        eclairer(j);
        jeu.equiper(m, j);
        j.updateInventory();
    }

    void eclairer(Player j) { if (mode.heure >= 0) j.setPlayerTime(mode.heure, false); if (mode.clair) j.addPotionEffect(new PotionEffect(PotionEffectType.NIGHT_VISION, Integer.MAX_VALUE, 0, true, false), true); }

    // Immobile pendant le décompte, sans à-coups, côté joueur : il plane au ras du sol, à vitesse nulle. Courir en
    // sautant pousserait même sans vitesse, et le jeu ne saute que d'un sol : en vol, rien ne bouge. (Vider sa
    // nourriture l'empêchait aussi de courir, mais la barre se voyait.)
    static void figer(Player j, boolean oui) {
        j.setWalkSpeed(oui ? 0 : .2f); j.setFlySpeed(oui ? 0 : .1f);
        j.setAllowFlight(oui); j.setFlying(oui);
    }

    void tic() {
        if (etat == Etat.DECOMPTE) {
            if (reste <= 0) { lancer(); return; }
            if (reste % 20 == 0) {
                int s = reste / 20;
                for (Player j : presents()) { if (s <= 3 || s == 5) Texte.titre(j, s <= 3 ? (s == 1 ? "§c" : s == 2 ? "§6" : "§e") + s : "§b" + mode.nom, equipes.size() == 2 && points > 1 ? score() : "", 0, 18, 4); Texte.son(j, Sound.NOTE_PLING, .7f, 1); }
            }
            reste--;
            return;
        }
        if (etat == Etat.ENTRE) { if (--reste <= 0) { remettre(); manche++; manche(3); } return; }
        if (etat == Etat.FINI) { if (--reste <= 0) fermer(); else jeu.fete(); return; }
        jeu.tic();
        if (etat != Etat.COURS) return;
        for (Combattant m : combattants.values()) {
            if (!m.present) continue;
            Player j = m.joueur();
            if (j == null) continue;
            if (pvp.tic % 20 == 0) { m.pings += Affichage.ping(j); m.releves++; }
            if (!m.vivant) {
                if (m.retour >= 0) { int d = m.retour - pvp.tic; if (d <= 0) revenir(m, j); else if (d % 20 == 0) Texte.titre(j, "§c" + d / 20, "", 0, 18, 2); }
                continue;
            }
            Location l = j.getLocation();
            if (l.getY() < terrain.carte.yMort) { tomber(m, j); if (etat != Etat.COURS) return; continue; }
            if (mode.but == Mode.But.PONT) { buts(m, j, l); if (etat != Etat.COURS) return; }
            if (mode.but == Mode.But.LIT_SAUT && !chacun && terrain.carte.surLit(1 - m.equipe.n, terrain.x(l), l.getY(), terrain.z(l))) { marquer(m, "§7a sauté dans le lit"); return; }
            if (m.perle > 0) {
                long d = m.perle - System.currentTimeMillis();
                if (d <= 0) { m.perle = 0; j.setExp(0); j.setLevel(0); Texte.barre(j, "§aPerle prête"); }
                else { j.setExp((float) Math.min(1, d / (mode.perle * 1000))); j.setLevel((int) Math.ceil(d / 1000.0)); }
            }
            if (m.fleche >= 0 && pvp.tic >= m.fleche) { m.fleche = -1; if (!j.getInventory().contains(Material.ARROW)) { ItemStack f = new ItemStack(Material.ARROW); if (j.getInventory().getItem(8) == null) j.getInventory().setItem(8, f); else j.getInventory().addItem(f); } }
        }
        // Au bout d'un moment (15 minutes d'ordinaire), personne ne gagnera plus.
        if (!libre && System.currentTimeMillis() - debut > mode.limite * 60_000L) jeu.tempsEcoule();
    }

    void lancer() {
        etat = Etat.COURS;
        debutManche = System.currentTimeMillis();
        if (debut == 0) debut = debutManche;
        for (Combattant m : combattants.values()) { Player j = m.joueur(); if (m.present && j != null && mode.figer && !libre) figer(j, false); }
        if (!libre) for (Player j : presents()) { Texte.titre(j, mode.frapper ? "§aCombat !" : "§aC'est parti !", "", 0, 12, 6); Texte.son(j, Sound.NOTE_PLING, .8f, 2); }
        jeu.commencer();
    }

    String score() { return equipes.get(0).couleur + "" + equipes.get(0).points + " §7- " + equipes.get(1).couleur + equipes.get(1).points; }

    // ---------- coups, morts ----------

    void coup(Combattant a, Combattant v, Player ja, Player jv) {
        v.dernier = a.id; v.dernierCoup = System.currentTimeMillis();
        a.coups++; a.serie++; v.serie = 0;
        if (a.serie > a.meilleureSerie) a.meilleureSerie = a.serie;
        if (!ja.isOnGround() && ja.getFallDistance() > 0 && !ja.hasPotionEffect(PotionEffectType.BLINDNESS)) a.critiques++;
        if (mode.but == Mode.But.COUPS && etat == Etat.COURS) {
            int total = a.equipe.membres.stream().mapToInt(m -> m.coups).sum();
            if (total >= mode.coups * a.equipe.membres.size()) { v.vivant = false; garder(v, jv); finir(a.equipe); }
        }
        if (etat == Etat.COURS) jeu.coup(a, v, ja, jv);
    }

    void garder(Combattant m, Player j) {
        m.sac = copie(j.getInventory().getContents()); m.armure = copie(j.getInventory().getArmorContents()); m.sante = j.getHealth(); m.effets = new ArrayList<>(j.getActivePotionEffects());
    }

    static ItemStack[] copie(ItemStack[] t) { ItemStack[] c = new ItemStack[t.length]; for (int i = 0; i < t.length; i++) c[i] = t[i] == null ? null : t[i].clone(); return c; }

    void tomber(Combattant m, Player j) { mourir(m, j, true); }

    // Reviendra-t-il après cette mort ? Compte la vie perdue des modes à vies.
    boolean revient(Combattant m) { return mode.respawn() && !(mode.but == Mode.But.LITS && !m.equipe.lit) && !(mode.but == Mode.But.VIES && --m.vies <= 0); }

    // Le rang des équipes qui viennent d'être éliminées, d'après ce qu'il en reste.
    void ranger() {
        int restent = (int) equipes.stream().filter(Equipe::enVie).count();
        for (Equipe e : equipes) if (e.rang == 0 && !e.enVie()) e.rang = restent + 1;
    }

    // Blesse sans coup d'épée ni flèche (explosion, tempête). La 1.8 n'annonce pas ces dégâts-là : le joueur
    // mourrait pour de bon, et serait compté comme parti.
    void blesser(Combattant m, Player j, double d) { if (d >= j.getHealth() + ((org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer) j).getHandle().getAbsorptionHearts()) mourir(m, j, false); else j.damage(d); }

    void mourir(Combattant m, Player j, boolean chute) {
        if (!m.vivant || etat != Etat.COURS) return;
        Combattant t = m.dernier != null && System.currentTimeMillis() - m.dernierCoup < 10_000 ? combattants.get(m.dernier) : null;
        if (t == m) t = null;
        m.morts++;
        if (t != null) { t.tues++; Player jt = t.joueur(); if (jt != null) { Texte.son(jt, Sound.SUCCESSFUL_HIT, 1, 1); if (libre) recompenser(t, jt); } }
        boolean definitif = !jeu.revient(m);
        jeu.mort(m, j, t, definitif);
        String recit = jeu.recit(m, t);
        if (!mode.secret) annoncer(m.equipe.couleur + m.nom + (recit != null ? recit : t == null ? (chute ? jeu.chute(m) : " §7est mort") : " §7a été " + (chute ? "poussé dans le vide" : "tué") + " par " + t.equipe.couleur + t.nom + (libre ? " §7(§c" + Texte.dixieme(t.joueur() == null ? 0 : t.joueur().getHealth() / 2) + "❤§7)" : ""))
            + (mode.respawn() && definitif ? " §c§lÉLIMINÉ" : mode.but == Mode.But.VIES ? " §7(" + m.vies + " vie" + Texte.s(m.vies) + ")" : ""));
        m.dernier = null; m.serie = 0;
        if (libre) { j.setHealth(j.getMaxHealth()); placer(m, j, false); return; }
        if (!definitif) {
            if (mode.reapparition == 0) { placer(m, j, false); Texte.son(j, Sound.HURT_FLESH, 1, 1); return; }
            m.vivant = false; m.retour = pvp.tic + mode.reapparition;
            fantome(j, chute);
            return;
        }
        garder(m, j); m.sante = 0;
        m.vivant = false; m.tenu = dureeManche();
        if (jeu.eliminer(m, j)) return;
        ranger();
        List<Equipe> restent = equipes.stream().filter(Equipe::enVie).toList();
        // Une mort se voit : le corps tombe là où il était, avec un éclair, et le joueur devient spectateur.
        if (!chute) { Cadavre.poser(j, presents()); jeu.eclat(j.getLocation()); }
        if (restent.size() <= 1) { manche(restent.isEmpty() ? null : restent.get(0), j); }
        else fantome(j, chute);
    }

    void eclair(Location l) { terrain.monde.strikeLightningEffect(l); }

    void recompenser(Combattant t, Player j) { j.setHealth(j.getMaxHealth()); equiper(t, j); t.perle = 0; j.setExp(0); j.setLevel(0); }

    // Fin d'une manche : un point, puis la suite ou la victoire.
    void manche(Equipe e, Player tombe) {
        if (e == null) { finir(null); return; }
        e.points++;
        if (e.points >= points) { finir(e); return; }
        etat = Etat.ENTRE; reste = 30;
        for (Player p : presents()) Texte.titre(p, e.couleur + (chacun ? e.nom : e.court()), chacun || equipes.size() > 2 ? "§7remporte la manche" : score(), 0, 25, 5);
        son(Sound.LEVEL_UP, 1.4f);
        if (tombe != null) fantome(tombe, true);
    }

    void fantome(Player j, boolean aCouvert) {
        pvp.neuf(j);
        eclairer(j);
        j.setGameMode(GameMode.SPECTATOR);
        Location l = j.getLocation();
        if (aCouvert || !terrain.proche(l) || l.getY() < terrain.carte.yVue) j.teleport(terrain.centre(terrain.carte.vue));
        else j.teleport(l.add(0, 2, 0));
    }

    void revenir(Combattant m, Player j) { m.vivant = true; m.retour = -1; placer(m, j, false); montrer(); }

    // ---------- buts et lits ----------

    void buts(Combattant m, Player j, Location l) {
        double x = terrain.x(l), z = terrain.z(l), y = l.getY();
        if (chacun) return;
        if (terrain.carte.but(m.equipe.n).contient(x, y, z)) { tomber(m, j); return; }
        if (terrain.carte.but(1 - m.equipe.n).contient(x, y, z)) marquer(m, "§7a marqué");
    }

    void marquer(Combattant m, String quoi) {
        m.buts++; m.equipe.points++;
        annoncer(m.equipe.couleur + m.nom + " " + quoi + " §8(" + score() + "§8)");
        son(Sound.LEVEL_UP, 1);
        if (m.equipe.points >= points) { finir(m.equipe); return; }
        for (Player p : presents()) Texte.titre(p, m.equipe.couleur + m.nom, score(), 0, 30, 5);
        for (Combattant c : combattants.values()) if (c.present && c.joueur() != null && !c.vivant) { c.vivant = true; c.retour = -1; }
        if (mode.remettre) remettre();
        manche(3);
    }

    // Lit cassé : 0 rouge, 1 bleu, d'après le camp où il est. Vrai si c'est fait.
    boolean casserLit(Combattant m, Block b) {
        int camp = b.getZ() < terrain.oz ? 0 : 1;
        Equipe e = equipes.get(camp);
        if (e == m.equipe) { Player j = m.joueur(); if (j != null) Texte.barre(j, "§cC'est ton lit"); return false; }
        if (!e.lit) return false;
        e.lit = false;
        for (int dz = -1; dz <= 1; dz++) { Block x = b.getRelative(0, 0, dz); if (x.getType() == Material.BED_BLOCK && x != b) x.setTypeIdAndData(0, (byte) 0, false); }
        b.setTypeIdAndData(0, (byte) 0, false);
        m.buts++;
        annoncer("§f§lLIT DÉTRUIT §8» " + m.equipe.couleur + m.nom + " §7a cassé le lit " + e.couleur + e.nom.toLowerCase());
        for (Player p : presents()) { boolean victime = membre(p) != null && membre(p).equipe == e; Texte.titre(p, victime ? "§cLit détruit" : "", victime ? "§fTu ne reviendras plus" : e.couleur + "Lit " + e.nom.toLowerCase() + " détruit", 0, 40, 10); Texte.son(p, victime ? Sound.WITHER_DEATH : Sound.ENDERDRAGON_GROWL, .7f, 1); }
        return true;
    }

    // ---------- fin ----------

    void remettre() { poses.clear(); terrain.nettoyer(); for (Equipe e : equipes) e.lit = true; }

    void finir(Equipe e) {
        if (etat == Etat.FINI) return;
        e = jeu.gagnante(e);
        etat = Etat.FINI; reste = 70; gagnante = e;
        ranger();
        if (e != null) e.rang = 1;
        jeu.finir();
        for (Combattant m : combattants.values()) {
            Player j = m.joueur();
            if (!m.present || j == null) continue;
            if (m.vivant || m.sac == null) garder(m, j);
            figer(j, false);
            boolean gagne = m.equipe == e;
            Texte.titre(j, e == null ? "§eÉgalité" : gagne ? "§6§lVICTOIRE" : "§c§lDÉFAITE", jeu.fin() != null ? jeu.fin() : e == null ? "" : e.couleur + (chacun ? e.nom : e.court()) + " §7l'emporte", 0, 50, 10);
            Texte.son(j, gagne ? Sound.LEVEL_UP : Sound.NOTE_BASS, 1, gagne ? 1 : .6f);
            if (m.vivant && e != null && !gagne) fantome(j, false);
            else if (gagne) { j.setHealth(j.getMaxHealth()); j.setFireTicks(0); j.setAllowFlight(true); }
            else if (!m.vivant) fantome(j, false);
        }
        for (UUID u : spectateurs) { Player j = Bukkit.getPlayer(u); if (j != null && e != null) Texte.titre(j, e.couleur + (chacun ? e.nom : e.court()), jeu.fin() != null ? jeu.fin() : "§7remporte le combat", 0, 50, 10); }
        pvp.resultats.terminer(this);
        pvp.journal.combat(this, combattants.values().stream().anyMatch(m -> m.abandon) ? "abandon" : e == null ? "egalite" : "victoire");
        jeu.fini();
    }

    // Tout le monde au lobby, terrain rendu.
    void fermer() {
        for (Player j : presents()) { pvp.combats.remove(j.getUniqueId()); pvp.accueil.accueillir(j, true); }
        spectateurs.clear();
        pvp.enCours.remove(this);
        jeu.fermer();
        terrain.rendre();
        // Une arène vient de se libérer : peut-être celle qu'attendaient des joueurs de la file.
        Bukkit.getScheduler().runTask(pvp, pvp.attente::apparier);
    }

    // Un joueur s'en va (déconnexion ou /spawn).
    void partir(Player j, boolean deconnecte) {
        if (spectateurs.remove(j.getUniqueId())) return;
        Combattant m = membre(j);
        if (m == null || !m.present) return;
        if (etat != Etat.FINI && m.vivant) garder(m, j);
        // Éliminé d'une partie à plusieurs, il peut s'en aller sans rien interrompre.
        boolean elimine = mode.partie() && points == 1 && m.tenu >= 0;
        m.present = false; m.vivant = false; m.retour = -1; m.abandon = !elimine; m.rentre = !deconnecte;
        if (libre) { pvp.resultats.quitterLibre(this, m, "depart"); combattants.remove(m.id); equipes.remove(m.equipe); if (combattants.isEmpty()) { etat = Etat.FINI; reste = 0; } return; }
        if (etat == Etat.FINI) return;
        if (!elimine) annoncer(m.equipe.couleur + m.nom + " §7a quitté " + (mode.partie() ? "la partie" : "le combat"));
        if (m.tenu < 0) m.tenu = etat == Etat.COURS ? dureeManche() : 0;
        if (jeu.partir(m, j)) return;
        ranger();
        List<Equipe> restent = equipes.stream().filter(Equipe::presente).toList();
        if (restent.size() <= 1) { finir(restent.isEmpty() ? null : restent.get(0)); return; }
        if (etat == Etat.COURS) jeu.parti(m);
    }

    void entrerLibre(Player j) {
        int n = 0;
        while (true) { int k = n; if (equipes.stream().noneMatch(e -> e.n == k)) break; n++; }
        Equipe e = new Equipe(n, j.getName(), COULEURS[n % COULEURS.length], TEINTURES[n % TEINTURES.length]);
        Combattant m = new Combattant(j.getUniqueId(), j.getName(), e);
        e.membres.add(m); equipes.add(e); combattants.put(m.id, m);
        pvp.combats.put(m.id, this);
        placer(m, j, false); montrer();
    }

    void regarder(Player j) {
        spectateurs.add(j.getUniqueId());
        pvp.combats.put(j.getUniqueId(), this);
        pvp.neuf(j);
        eclairer(j);
        j.setGameMode(GameMode.SPECTATOR);
        j.teleport(terrain.centre(terrain.carte.vue));
        Texte.ligne(j, Texte.PREFIXE + "Tu regardes §b" + mode.nom + "§f. ", Texte.bouton("§c[Quitter]", "/spawn", "§7Revenir au lobby"));
    }

    long dureeManche() { return debutManche == 0 ? 0 : (System.currentTimeMillis() - debutManche) / 1000; }

    long duree() { return debut == 0 ? 0 : (System.currentTimeMillis() - debut) / 1000; }
}
