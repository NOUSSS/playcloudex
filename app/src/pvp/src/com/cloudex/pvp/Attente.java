package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import org.bukkit.Bukkit;
import org.bukkit.Sound;
import org.bukkit.entity.Player;

// La file (1v1 et 2v2, un mode ou plusieurs, null : n'importe lequel), annoncée au lobby. Et la salle
// d'attente des parties à plusieurs (Mode.partie) : une place de taille 0. La partie part quand tous ont mis
// « Prêt » (pas de compte à rebours).
final class Attente {
    static final class Place {
        final List<UUID> joueurs; final int taille; final List<Mode> modes; final long depuis = System.currentTimeMillis();
        final Set<UUID> prets = new HashSet<>();    // salle d'attente seulement
        Place(List<UUID> j, int t, List<Mode> m) { joueurs = j; taille = t; modes = m; }
        boolean salle(Mode m) { return taille == 0 && modes.contains(m); }
        boolean veut(Mode m) { return modes == null || modes.contains(m); }
    }

    final Pvp pvp;
    final Set<Mode> pleines = new HashSet<>();    // tous prêts, mais plus d'arène : dit une seule fois
    final Map<UUID, Place> places = new LinkedHashMap<>();    // par joueur, une même place pour un duo

    private final Cadence bruits = new Cadence(5000, 6);   // allées et venues dites à la salle

    Attente(Pvp pvp) { this.pvp = pvp; }

    Place de(Player j) { return places.get(j.getUniqueId()); }

    // Où ce joueur doit être : la salle du jeu qu'il attend, une fois bâtie. null : le lobby.
    Salle lieu(Player j) { Place p = de(j); Salle s = p != null && p.taille == 0 ? pvp.salles.get(p.modes.get(0)) : null; return s != null && s.prete ? s : null; }

    long enAttente(Mode m, int taille) { return places.values().stream().filter(p -> p.taille == taille && p.modes != null && p.veut(m)).count(); }

    // Clic sur un mode : on l'ajoute à sa recherche, ou on l'en retire.
    void basculer(Player j, Mode mode, int taille) {
        if (!pvp.groupes.choisit(j)) return;
        Place p = de(j);
        if (p != null && p.taille == taille && p.modes != null && p.modes.contains(mode)) {
            p.modes.remove(mode);
            if (p.modes.isEmpty()) quitter(j, true); else Texte.dire(j, "§7Tu ne cherches plus de " + mode.nom + ".");
            return;
        }
        if (p != null && p.taille == taille && p.modes != null) { if (pvp.enPanne(mode, 2 * taille)) { Texte.dire(j, Pvp.panne(mode)); return; } p.modes.add(mode); annoncer(j, p, mode); apparier(); return; }
        entrer(j, mode, taille);
    }

    void entrer(Player j, Mode mode, int taille) { if (pvp.groupes.choisit(j)) emmener(j, mode, taille); }

    // Avec tout son groupe, chef ou non.
    void emmener(Player j, Mode mode, int taille) {
        if (mode != null && mode.partie()) taille = 0;
        if (!pvp.libre(j)) { Texte.dire(j, "§cRetourne d'abord au lobby."); return; }
        // Déjà dans cette salle (bouton [Rejoindre] d'un autre) : garder sa place et son « Prêt ».
        if (taille == 0 && de(j) != null && de(j).salle(mode)) return;
        List<Player> l = pvp.groupes.equipe(j);
        if (l.size() > 1 && taille == 1) { Texte.dire(j, "§cTu es dans un groupe : 2v2, ou combat de groupe."); return; }
        if (taille == 0 && l.size() > mode.max) { Texte.dire(j, "§cTon groupe est trop grand : " + mode.max + " joueurs au plus."); return; }
        if (taille > 0 && l.size() > taille) { Texte.dire(j, "§cTon groupe est trop grand pour du " + taille + "v" + taille + " : choisis « Entre nous »."); return; }
        for (Player x : l) if (!pvp.libre(x)) { Texte.dire(j, "§c" + x.getName() + " n'est pas au lobby."); return; }
        if (mode != null && pvp.enPanne(mode, 2 * taille)) { Texte.dire(j, Pvp.panne(mode)); return; }
        // Après les refus : un clic refusé ne fait pas perdre sa place à tout le groupe. Chacun quitte ce qu'il attendait, pas que j.
        List<UUID> ids = new ArrayList<>();
        for (Player x : l) { ids.add(x.getUniqueId()); quitter(x, false); }
        pvp.rejouer.quitter(l);
        Place p = new Place(ids, taille, mode == null ? null : new ArrayList<>(List.of(mode)));
        for (UUID u : ids) places.put(u, p);
        for (Player x : l) { Texte.son(x, Sound.CLICK, 1, 1.2f); if (taille == 0) pvp.accueil.placer(x, lieu(x)); else pvp.accueil.barre(x); }
        annoncer(j, p, mode);
        boolean salle = taille == 0 && pvp.travaux.presser(mode), arene = mode != null && pvp.travaux.presser(mode.carte);
        if (arene || salle) for (Player x : l) Texte.dire(x, salle ? "§7La salle d'attente se construit encore, tu y seras dans quelques secondes." : "§7L'arène se construit encore, la partie part dès qu'elle est prête.");
        apparier();
    }

    void annoncer(Player j, Place p, Mode mode) {
        String quoi = (mode == null ? "n'importe quel mode" : mode.nom) + (p.taille > 1 ? " §f" + p.taille + "v" + p.taille : "");
        if (p.taille == 0) {
            int n = joueurs(mode);
            if (bruits.passe(j.getUniqueId())) for (Player x : joueurs(salle(mode))) Texte.dire(x, "§b" + mode.nom + " §8· §f" + (p.joueurs.contains(x.getUniqueId()) ? "" : j.getName() + (p.joueurs.size() > 1 ? " et son groupe attendent" : " attend") + " aussi §8· ") + "§7" + n + " joueur" + Texte.s(n));
        } else Texte.dire(j, "Recherche : §b" + quoi);
        if (pvp.annonces.passe(j.getUniqueId())) for (Player x : Bukkit.getOnlinePlayers()) if (x != j && pvp.libre(x) && !p.joueurs.contains(x.getUniqueId()) && !(p.taille == 0 && de(x) != null && de(x).salle(mode)))
            Texte.ligne(x, Texte.PREFIXE + "§b" + j.getName() + " §7cherche §f" + quoi + " ", Texte.bouton("§a[Rejoindre]", "/file " + (mode == null ? "tous" : mode.id) + (p.taille > 1 ? " " + p.taille : ""), p.taille == 0 ? "§7Aller dans la salle d'attente" : "§7Jouer tout de suite"));
    }

    void quitter(Player j, boolean dire) {
        pvp.travaux.oublier(j);
        Place p = places.get(j.getUniqueId());
        if (p == null) return;
        for (UUID u : p.joueurs) { places.remove(u); Player x = Bukkit.getPlayer(u); if (x != null) { if (dire) Texte.dire(x, p.taille == 0 ? "§7Tu quittes la salle d'attente." : "§7Recherche arrêtée."); pvp.accueil.barre(x); } }
        if (dire && p.taille == 0 && bruits.passe(j.getUniqueId())) for (Player x : joueurs(salle(p.modes.get(0)))) Texte.dire(x, "§b" + j.getName() + " §7quitte la salle d'attente.");
    }

    // Les jeux dont aucune arène n'a pu être bâtie : personne ne les attend pour rien.
    void renoncer() {
        for (Place p : new HashSet<>(places.values())) if (p.modes != null) for (Mode m : List.copyOf(p.modes)) if (pvp.enPanne(m, 2 * p.taille)) {
            List<Player> l = joueurs(List.of(p));
            for (Player x : l) Texte.dire(x, Pvp.panne(m));
            if (p.modes.size() > 1) p.modes.remove(m); else if (!l.isEmpty()) quitter(l.get(0), true);
        }
    }

    // Les premiers arrivés d'abord ; à égalité, un mode au hasard parmi ceux que tous veulent.
    void apparier() {
        for (int taille : new int[] { 1, 2 }) {
            List<Place> l = places.values().stream().distinct().filter(p -> p.taille == taille).toList();
            for (int i = 0; i < l.size(); i++) for (int k = i + 1; k < l.size(); k++) for (Mode m : communs(l.get(i), l.get(k))) {
                List<List<UUID>> camps = camps(l, i, k, m, taille);
                if (camps == null) continue;
                List<List<Player>> joueurs = new ArrayList<>();
                for (List<UUID> c : camps) { List<Player> x = new ArrayList<>(); for (UUID u : c) x.add(Bukkit.getPlayer(u)); joueurs.add(x); }
                Combat c = pvp.lancer(m, joueurs, true, 0);
                if (c == null) continue;
                c.file = true;
                return;
            }
        }
    }

    List<Mode> communs(Place a, Place b) {
        List<Mode> l = new ArrayList<>();
        for (Mode m : Mode.TOUS) if (!m.partie() && a.veut(m) && b.veut(m)) l.add(m);
        java.util.Collections.shuffle(l, pvp.hasard);
        return l;
    }

    // Les places i et k, complétées par toutes celles qui veulent ce mode, même arrivées avant k. null : pas assez de monde.
    static List<List<UUID>> camps(List<Place> l, int i, int k, Mode m, int taille) {
        List<Place> choisis = new ArrayList<>(List.of(l.get(i), l.get(k)));
        List<List<UUID>> camps = repartir(choisis, taille);
        for (int n = 0; camps == null && n < l.size(); n++) if (n != i && n != k && l.get(n).veut(m)) { choisis.add(l.get(n)); camps = repartir(choisis, taille); }
        return camps;
    }

    // ---------- parties à plusieurs ----------

    List<Place> salle(Mode m) { return places.values().stream().distinct().filter(p -> p.salle(m)).toList(); }

    int joueurs(Mode m) { return salle(m).stream().mapToInt(p -> p.joueurs.size()).sum(); }

    boolean pret(Player j) { Place p = de(j); return p != null && p.prets.contains(j.getUniqueId()); }

    // Ceux qui joueront la prochaine partie : les premiers arrivés. Si un gros groupe ne tient pas avec eux
    // et qu'ils sont alors trop peu, on part d'une place suivante. Vide : pas assez de monde.
    List<Place> prochains(Mode m) {
        List<Place> l = salle(m);
        for (int d = 0; d < l.size(); d++) {
            List<Place> r = new ArrayList<>();
            int n = 0;
            for (Place p : l.subList(d, l.size())) if (n + p.joueurs.size() <= m.max) { n += p.joueurs.size(); r.add(p); }
            if (n >= Math.max(2, m.min)) return r;
        }
        return List.of();
    }

    static boolean tousPrets(List<Place> l) { return !l.isEmpty() && l.stream().allMatch(p -> p.prets.containsAll(p.joueurs)); }

    static List<Player> joueurs(List<Place> l) { return l.stream().flatMap(p -> p.joueurs.stream()).map(Bukkit::getPlayer).filter(j -> j != null).toList(); }

    void basculerPret(Player j) { mettrePret(j, !pret(j)); }

    void mettrePret(Player j, boolean oui) {
        Place p = de(j);
        if (p == null || p.taille != 0) { Texte.dire(j, "§cTu n'es dans aucune salle d'attente."); return; }
        if (!(oui ? p.prets.add(j.getUniqueId()) : p.prets.remove(j.getUniqueId()))) return;
        Mode m = p.modes.get(0);
        pvp.accueil.barre(j);
        Texte.son(j, Sound.CLICK, 1, oui ? 1.5f : .8f);
        List<Player> l = joueurs(salle(m));
        if (!bruits.passe(j.getUniqueId())) l = List.of();
        String compte = " §7" + l.stream().filter(this::pret).count() + "/" + l.size();
        for (Player x : l) {
            String t = "§b" + j.getName() + (oui ? " §aest prêt" : " §cn'est plus prêt") + compte;
            if (x == j || pret(x) || !oui) Texte.dire(x, t);
            else { Texte.ligne(x, Texte.PREFIXE + t + " ", Texte.bouton("§a[Prêt]", "/pret", "§7La partie part quand tout le monde est prêt")); Texte.son(x, Sound.NOTE_PLING, 1, 1.5f); }
        }
        rappeler(m);
    }

    void tic() {
        for (Mode m : Mode.TOUS) if (m.partie()) {
            List<Place> l = prochains(m);
            if (!tousPrets(l)) pleines.remove(m);
            else if (!pleines.contains(m) || pvp.tic % 20 == 0) partir(m, l);
            if (pvp.tic % 20 == 0) rappeler(m);
        }
    }

    // Au-dessus de la barre : ce qui manque pour partir. Au parkour, le chrono a déjà cette place.
    void rappeler(Mode m) {
        List<Player> l = joueurs(salle(m)), jouent = joueurs(prochains(m));
        if (l.isEmpty()) return;
        List<String> absents = jouent.stream().filter(x -> !pret(x)).map(Player::getName).toList();
        int manque = Math.max(2, m.min) - l.size();
        String attend = manque > 0 ? "§7Il manque §f" + manque + " §7joueur" + Texte.s(manque)
            : jouent.isEmpty() ? "§7Ces groupes ne tiennent pas ensemble"
            : absents.isEmpty() ? pvp.travaux.enCours(m.carte) ? "§7L'arène finit de se construire" : "§7Une arène va se libérer"
            : "§7On attend §f" + (absents.size() > 3 ? absents.size() + " joueurs" : String.join("§7, §f", absents));
        for (Player j : l) if (pvp.parkour.de(j) == null)
            Texte.barre(j, !pret(j) ? "§eMets-toi prêt pour lancer la partie" : jouent.isEmpty() || jouent.contains(j) ? attend : "§7Partie pleine, tu joues la suivante");
    }

    void partir(Mode m, List<Place> l) {
        List<List<Player>> groupes = new ArrayList<>();
        for (Place p : l) groupes.add(new ArrayList<>(p.joueurs.stream().map(Bukkit::getPlayer).toList()));
        java.util.Collections.shuffle(groupes, pvp.hasard);
        if (pvp.lancer(m, equipes(groupes, m.parEquipe, m.equipes), false, 0) != null) { pleines.remove(m); return; }
        if (pvp.travaux.enCours(m.carte)) return;
        if (pleines.add(m)) for (Player j : joueurs(l)) Texte.dire(j, "§cToutes les arènes sont prises§7, la partie part dès qu'une se libère.");
    }

    // Des équipes aussi égales que possible, deux au moins, sans séparer un groupe tant qu'il tient.
    static <T> List<List<T>> equipes(List<List<T>> groupes, int parEquipe, int max) {
        int n = groupes.stream().mapToInt(List::size).sum(), k = Math.min(max, Math.max(2, (n + parEquipe - 1) / parEquipe));
        List<List<T>> l = new ArrayList<>(), tri = new ArrayList<>(groupes);
        for (int i = 0; i < k; i++) l.add(new ArrayList<>());
        tri.sort((a, b) -> b.size() - a.size());
        for (List<T> g : tri) {
            List<T> e = moindre(l);
            if (e.size() + g.size() <= parEquipe) e.addAll(g); else for (T x : g) moindre(l).add(x);
        }
        // Un seul groupe a rempli une équipe : il joue contre lui-même, coupé en deux.
        while (moindre(l).isEmpty()) { List<T> g = java.util.Collections.max(l, java.util.Comparator.comparingInt(List::size)); moindre(l).add(g.remove(g.size() - 1)); }
        return l;
    }

    static <T> List<T> moindre(List<List<T>> l) { return java.util.Collections.min(l, java.util.Comparator.comparingInt(List::size)); }

    // Deux camps complets avec ces places, dont on ne sépare jamais les joueurs. null : pas encore assez.
    static List<List<UUID>> repartir(List<Place> places, int taille) {
        List<UUID> a = new ArrayList<>(), b = new ArrayList<>();
        List<Place> tri = new ArrayList<>(places);
        tri.sort((x, y) -> y.joueurs.size() - x.joueurs.size());
        for (Place p : tri) if (a.size() + p.joueurs.size() <= taille) a.addAll(p.joueurs); else if (b.size() + p.joueurs.size() <= taille) b.addAll(p.joueurs);
        return a.size() == taille && b.size() == taille ? List.of(a, b) : null;
    }
}
