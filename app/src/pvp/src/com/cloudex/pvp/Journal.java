package com.cloudex.pvp;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.nio.file.StandardOpenOption;
import java.time.Instant;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import org.bukkit.entity.Player;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.inventory.ItemStack;

// Tous les combats, gardés pour toujours : une ligne JSON par combat, un fichier par mois
// (plugins/PVP/combats/2026-12.jsonl). Ils voyagent avec le monde. Champs : voir ligne() ; en ajouter ne gêne
// pas les lignes d'avant.
//
// Toutes les écritures du plugin passent par ici, hors du fil du jeu : un disque lent ferait saccader les
// combats.
final class Journal {
    static final Gson GSON = new GsonBuilder().disableHtmlEscaping().create();
    static final DateTimeFormatter MOIS = DateTimeFormatter.ofPattern("yyyy-MM").withZone(ZoneId.of("Europe/Paris"));

    static final long TAILLE_MAX = 16 << 20;   // d'un mois : au-delà, les combats s'écrivent sans les inventaires
    static final long FICHIER_MAX = 10 << 20;  // au-delà, la suite du mois va dans un autre fichier : le site n'en lit pas plus de 12 Mo (JOURNAL_MAX)

    final Pvp pvp;
    private volatile long taille;   // du mois en cours, à la dernière écriture
    private final Map<Path, String> enAttente = new java.util.concurrent.ConcurrentHashMap<>();
    final ExecutorService fil = Executors.newSingleThreadExecutor(r -> new Thread(r, "pvp-disque"));

    Journal(Pvp pvp) { this.pvp = pvp; }

    Path dossier() { return pvp.getDataFolder().toPath().resolve("combats"); }

    // fin : « victoire », « egalite », « abandon » (quelqu'un est parti) ou « arret » (serveur arrêté pendant).
    // Quitté pendant le premier décompte, ce n'est pas un combat, sauf classé : son ELO se relit ici.
    void combat(Combat c, String fin) {
        if (c.debut == 0 && !c.classe) return;
        Map<String, Object> l = ligne(c, fin);
        List<Object> equipes = new ArrayList<>();
        for (Combat.Equipe e : c.equipes) {
            Map<String, Object> x = new java.util.LinkedHashMap<>();
            x.put("nom", e.nom); x.put("points", e.points); x.put("gagne", e == c.gagnante);
            if (e.rang > 0) x.put("rang", e.rang);
            if (c.mode.but == Mode.But.LITS) x.put("lit", e.lit);
            List<Object> j = new ArrayList<>();
            for (Combat.Combattant m : e.membres) j.add(joueur(c, m));
            x.put("joueurs", j);
            equipes.add(x);
        }
        l.put("equipes", equipes);
        ajouter(l);
    }

    // Combat libre : une ligne par passage d'un joueur, puisqu'il ne finit jamais.
    void passage(Combat c, Combat.Combattant m, String fin) {
        Map<String, Object> l = ligne(c, fin);
        l.put("duree", (System.currentTimeMillis() - m.entree) / 1000);
        l.put("joueur", joueur(c, m));
        ajouter(l);
    }

    Map<String, Object> ligne(Combat c, String fin) {
        Map<String, Object> l = new java.util.LinkedHashMap<>();
        l.put("id", Long.toString(c.cree, 36) + "-" + c.id);
        l.put("fin", Instant.now().truncatedTo(java.time.temporal.ChronoUnit.SECONDS).toString());
        l.put("issue", fin); l.put("mode", c.mode.id); l.put("carte", c.terrain.carte.id); l.put("duree", c.duree());
        l.put("genre", c.libre ? "libre" : c.mode.partie() ? "partie" : c.chacun ? "chacun" : c.file ? "file" : "duel");
        if (!c.libre) { l.put("points", c.points); l.put("manches", c.manche); }
        return l;
    }

    Map<String, Object> joueur(Combat c, Combat.Combattant m) {
        Map<String, Object> x = new java.util.LinkedHashMap<>();
        x.put("uuid", m.id.toString()); x.put("nom", m.nom); x.put("tues", m.tues); x.put("morts", m.morts); x.put("coups", m.coups);
        x.put("serie", m.meilleureSerie); x.put("critiques", m.critiques);
        if (m.soins > 0) { x.put("soins", m.soins); x.put("soinsRates", m.soinsRates); }
        if (m.buts > 0) x.put("buts", m.buts);
        if (c.classe && m.eloApres > 0) { x.put("eloAvant", m.eloAvant); x.put("elo", m.eloApres); }
        if (m.releves > 0) x.put("ping", Math.round((double) m.pings / m.releves));
        if (m.tenu >= 0) x.put("tenu", m.tenu);
        if (!m.present) x.put("parti", true);
        if (!c.libre && m.sac != null) {
            x.put("vie", Math.round(m.sante * 10) / 10.0);
            if (c.debut > 0 && taille < TAILLE_MAX) { x.put("sac", objets(m.sac)); x.put("armure", objets(m.armure)); }
        }
        return x;
    }

    // « case:OBJET:variante x nombre » et ses enchantements ; les cases vides ne prennent pas de place.
    static List<String> objets(ItemStack[] t) {
        List<String> l = new ArrayList<>();
        for (int i = 0; i < t.length; i++) if (t[i] != null && t[i].getAmount() > 0) {
            StringBuilder b = new StringBuilder(i + ":" + t[i].getType().name() + ":" + t[i].getDurability() + " x" + t[i].getAmount());
            for (Map.Entry<Enchantment, Integer> e : t[i].getEnchantments().entrySet()) b.append(' ').append(e.getKey().getName()).append(e.getValue());
            l.add(b.toString());
        }
        return l;
    }

    void ajouter(Object ligne) {
        String t = GSON.toJson(ligne) + "\n";
        String mois = MOIS.format(Instant.now());
        fil.execute(() -> {
            try {
                Files.createDirectories(dossier());
                // « .suite » se range après « .jsonl » : l'ELO se refait dans l'ordre (Elo.refaire).
                Path f = dossier().resolve(mois + ".jsonl");
                int n = 1;
                while (Files.exists(f) && Files.size(f) >= FICHIER_MAX) f = dossier().resolve(String.format("%s.suite%02d.jsonl", mois, ++n));
                Files.writeString(f, t, StandardOpenOption.CREATE, StandardOpenOption.APPEND);
                taille = (n - 1) * FICHIER_MAX + Files.size(f);
            }
            catch (IOException e) { pvp.getLogger().warning("Combat pas écrit : " + e.getMessage()); }
        });
    }

    // Remplace un fichier entier, sans jamais le laisser à moitié écrit. Changé encore avant d'être écrit : une seule fois.
    void ecrire(Path f, String contenu) {
        if (enAttente.put(f, contenu) == null) fil.execute(() -> {
            String t = enAttente.remove(f);
            try {
                Files.createDirectories(f.getParent());
                Path n = f.resolveSibling(f.getFileName() + ".tmp");
                Files.writeString(n, t);
                Files.move(n, f, StandardCopyOption.REPLACE_EXISTING);
            } catch (IOException e) { pvp.getLogger().warning(f.getFileName() + " pas écrit : " + e.getMessage()); }
        });
    }

    // Attend que tout soit sur le disque : avant que l'appli n'envoie le monde.
    void attendre() { try { fil.submit(() -> { }).get(15, TimeUnit.SECONDS); } catch (Exception e) { pvp.getLogger().warning("Écritures pas finies : " + e); } }

    void fermer() {
        for (Combat c : pvp.enCours) {
            if (c.libre) for (Combat.Combattant m : c.combattants.values()) pvp.resultats.quitterLibre(c, m, "arret");
            else if (c.etat != Combat.Etat.FINI && c.debut > 0) {
                for (Combat.Combattant m : c.combattants.values()) { Player j = m.joueur(); if (j != null && m.present && m.vivant) c.garder(m, j); }
                combat(c, "arret");
            }
        }
        attendre();
        fil.shutdown();
    }
}
