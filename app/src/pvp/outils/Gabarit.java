import java.util.*;
import net.minecraft.server.v1_8_R3.*;
import org.bukkit.Bukkit;
import org.bukkit.craftbukkit.v1_8_R3.CraftWorld;
import org.bukkit.event.*;
import org.bukkit.event.server.ServerCommandEvent;
import org.bukkit.plugin.java.JavaPlugin;

// Plugin d'essai, jamais livré : parcourt chaque map du Murder et du Prop Hunt avec le corps d'un joueur (0,6 sur 1,8)
// et les vraies formes des blocs, et compte les cases d'où l'on ne peut plus rejoindre le cœur. Cachette.parcourir ne
// connaît que des blocs entiers : il croit franchissable un escalier trop bas sous son plafond.
// Console : « gabarit » (à pied et en sautant), « gabarit marche » (sans sauter), « gabarit secrets » (échelles et
// passages compris : tout doit être à zéro). Détail, case par case : gabarit-<carte>.txt dans le dossier du serveur.
public class Gabarit extends JavaPlugin implements Listener {
    static final double DEMI = .3, HAUT = 1.8, PAS = .25, CHUTE = 3.3, E = 1e-5;
    static final int OX = 640, BORD = 58;   // le milieu des cartes, le bord de l'île

    record Case(int x, int y, int z) {      // au quart de bloc, la hauteur au seizième
        static Case de(double x, double y, double z) { return new Case((int) Math.round(x * 4), (int) Math.round(y * 16), (int) Math.round(z * 4)); }
    }

    WorldServer monde;
    int oz;
    boolean saut, secrets;
    final Map<BlockPosition, List<AxisAlignedBB>> formes = new HashMap<>();
    final Set<BlockPosition> ouverts = new HashSet<>();   // les portes des passages secrets

    @Override public void onEnable() { getServer().getPluginManager().registerEvents(this, this); }

    static Object champ(Object o, Class<?> c, String nom) throws ReflectiveOperationException { var f = c.getDeclaredField(nom); f.setAccessible(true); return f.get(o); }

    BlockPosition ici(double x, double y, double z) { return new BlockPosition(OX + Math.floor(x), Math.floor(y), oz + Math.floor(z)); }

    List<AxisAlignedBB> forme(BlockPosition p) {
        return formes.computeIfAbsent(p, k -> {
            List<AxisAlignedBB> l = new ArrayList<>();
            IBlockData d = monde.getType(k);
            if (!ouverts.contains(k) && d.getBlock() != Blocks.LADDER) d.getBlock().a(monde, k, d, new AxisAlignedBB(k.getX() - 1, k.getY() - 1, k.getZ() - 1, k.getX() + 2, k.getY() + 3, k.getZ() + 2), l, null);
            return l;
        });
    }

    // Les formes qui touchent la colonne du corps, du bloc bas au bloc haut.
    List<AxisAlignedBB> colonne(double x, double z, double bas, double haut) {
        List<AxisAlignedBB> l = new ArrayList<>();
        double ax = x - DEMI + E, bx = x + DEMI - E, az = z - DEMI + E, bz = z + DEMI - E;
        for (double i = Math.floor(ax); i <= bx; i++) for (double k = Math.floor(az); k <= bz; k++) for (double y = Math.floor(bas); y <= haut; y++)
            for (AxisAlignedBB q : forme(ici(i, y, k))) if (q.a - OX < bx && q.d - OX > ax && q.c - oz < bz && q.f - oz > az) l.add(q);
        return l;
    }

    boolean libre(double x, double y, double z, double haut) { return colonne(x, z, y - 1, y + haut).stream().noneMatch(q -> q.b < y + haut - E && q.e > y + E); }

    boolean echelle(double x, double y, double z) { return secrets && monde.getType(ici(x, y + .01, z)).getBlock() == Blocks.LADDER; }

    // Où l'on s'arrête en tombant de là ; rien si c'est trop haut.
    Case poser(double x, double y, double z) {
        double sol = colonne(x, z, y - 5, y).stream().mapToDouble(q -> q.e).filter(h -> h <= y + E).max().orElse(-1);
        for (double h = Math.ceil(y * 4) / 4; h >= Math.max(sol, y - CHUTE); h -= PAS) if (echelle(x, h, z)) return Case.de(x, h, z);
        return y - sol > CHUTE ? null : Case.de(x, sol, z);
    }

    List<Case> voisins(Case o) {
        List<Case> l = new ArrayList<>();
        double x = o.x / 4.0, y = o.y / 16.0, z = o.z / 4.0;
        if (echelle(x, y, z)) for (double d : new double[] { PAS, -PAS }) if (libre(x, y + d, z, HAUT)) l.add(poser(x, y + d, z));
        for (int d = 0; d < 4; d++) {
            double a = x + (d == 0 ? PAS : d == 1 ? -PAS : 0), b = z + (d == 2 ? PAS : d == 3 ? -PAS : 0);
            if (Math.abs(a) > BORD || Math.abs(b) > BORD) continue;
            for (double h : saut ? new double[] { 0, .0625, .5, 1, 1.25 } : new double[] { 0, .0625, .5, .5625 }) {
                if (h > 0 && !libre(x, y, z, HAUT + h)) break;   // la tête cogne avant d'être monté
                if (libre(a, y + h, b, HAUT)) { l.add(poser(a, y + h, b)); break; }
            }
        }
        l.removeIf(Objects::isNull);
        return l;
    }

    @EventHandler public void commande(ServerCommandEvent e) throws Exception {
        List<String> mots = List.of(e.getCommand().split(" "));
        if (!mots.get(0).equals("gabarit")) return;
        e.setCommand("list");
        saut = !mots.contains("marche");
        secrets = mots.contains("secrets");
        monde = ((CraftWorld) Bukkit.getWorlds().get(0)).getHandle();
        List<?> cartes = (List<?>) champ(null, Class.forName("com.cloudex.pvp.Cartes"), "TOUTES");
        for (int i = 0; i < cartes.size(); i++) {
            Object carte = cartes.get(i), cachette = champ(carte, carte.getClass(), "cachette");
            if (cachette != null) parcourir((String) champ(carte, carte.getClass(), "id"), i * 320, cachette);
        }
    }

    void parcourir(String nom, int origine, Object cachette) throws Exception {
        oz = origine;
        formes.clear();
        ouverts.clear();
        if (secrets) for (Object p : (Object[]) champ(cachette, cachette.getClass(), "passages")) for (int h = 0; h < 2; h++) ouverts.add(ici((int) champ(p, p.getClass(), "x"), (int) champ(p, p.getClass(), "y") + h, (int) champ(p, p.getClass(), "z")));

        // Tout ce qu'on atteint depuis chaque case, puis le chemin à l'envers depuis le cœur.
        List<?> places = (List<?>) champ(cachette, cachette.getClass(), "places");
        Map<int[], Case> departs = new LinkedHashMap<>();
        Map<Case, List<Case>> venus = new HashMap<>();
        Set<Case> vus = new HashSet<>();
        ArrayDeque<Case> file = new ArrayDeque<>();
        for (Object o : places) {
            int[] p = (int[]) o;
            Case c = null;
            for (double h = 0; h <= 1 && c == null; h += .0625) if (libre(p[0] + .5, p[1] + h, p[2] + .5, HAUT)) c = poser(p[0] + .5, p[1] + h, p[2] + .5);
            departs.put(p, c);
            if (c != null && vus.add(c)) file.add(c);
        }
        while (!file.isEmpty()) { Case c = file.poll(); for (Case v : voisins(c)) { venus.computeIfAbsent(v, k -> new ArrayList<>()).add(c); if (vus.add(v)) file.add(v); } }
        int[] h = (int[]) champ(cachette, cachette.getClass(), "coeur");
        Case coeur = poser(h[0] + .5, h[1] + .5, h[2] + .5);
        Set<Case> retour = new HashSet<>(Set.of(coeur));
        file.add(coeur);
        while (!file.isEmpty()) for (Case v : venus.getOrDefault(file.poll(), List.of())) if (retour.add(v)) file.add(v);

        TreeMap<Integer, int[]> bilan = new TreeMap<>();
        try (var sortie = new java.io.PrintWriter("gabarit-" + nom + ".txt")) {
            departs.forEach((p, c) -> {
                int[] n = bilan.computeIfAbsent(p[1], k -> new int[2]);
                n[0]++;
                if (!retour.contains(c)) { n[1]++; sortie.println(p[0] + " " + p[1] + " " + p[2]); }
            });
        }
        bilan.forEach((y, n) -> System.out.println("GABARIT " + nom + ", hauteur " + y + " : " + n[0] + " cases, " + n[1] + " sans retour"));
        System.out.println("GABARIT " + nom + ", total : " + bilan.values().stream().mapToInt(n -> n[1]).sum() + " sans retour");
        // Au Prop Hunt, on part en rond autour du cœur (PropHunt.hall) : personne dans un meuble.
        for (int a = 0; a < 360; a += 5) if (!libre(h[0] + .5 + Math.cos(Math.toRadians(a)) * 1.8, h[1] + .0625, h[2] + .5 + Math.sin(Math.toRadians(a)) * 1.8, HAUT)) System.out.println("GABARIT " + nom + ", départ pris à " + a + " degrés");
    }
}
