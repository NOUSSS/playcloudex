package com.cloudex.cloudex;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.IOException;
import java.lang.reflect.Method;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.HexFormat;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ThreadLocalRandom;
import java.util.regex.Pattern;
import java.util.stream.Stream;
import net.kyori.adventure.text.Component;
import net.kyori.adventure.text.event.ClickEvent;
import net.kyori.adventure.text.event.HoverEvent;
import net.kyori.adventure.text.format.NamedTextColor;
import net.kyori.adventure.text.format.TextDecoration;
import net.kyori.adventure.text.serializer.plain.PlainTextComponentSerializer;
import org.bukkit.Bukkit;
import org.bukkit.Chunk;
import org.bukkit.Material;
import org.bukkit.Nameable;
import org.bukkit.SoundCategory;
import org.bukkit.World;
import org.bukkit.block.Bed;
import org.bukkit.block.Bell;
import org.bukkit.block.Block;
import org.bukkit.block.BlockFace;
import org.bukkit.block.BlockState;
import org.bukkit.block.DecoratedPot;
import org.bukkit.block.EnderChest;
import org.bukkit.block.Sign;
import org.bukkit.block.TileState;
import org.bukkit.block.data.BlockData;
import org.bukkit.block.data.type.Leaves;
import org.bukkit.command.CommandSender;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Hanging;
import org.bukkit.entity.LivingEntity;
import org.bukkit.entity.Player;
import org.bukkit.inventory.BlockInventoryHolder;
import org.bukkit.loot.Lootable;
import org.bukkit.scheduler.BukkitTask;
import org.bukkit.util.BoundingBox;

// Ce qu'un agent construit (Ia) : posé peu à peu pour qu'on le voie, et annulable. Chaque construction garde les blocs d'avant dans
// plugins/Cloudex/constructions, qui voyage avec le monde.
final class Construction {
    static final int BLOCS_MAX = 32768, GARDEES = 30, COTE_MAX = 256;
    static final int TOURS = 300;            // une construction dure 15 s au plus, sans les blocs qui attendent quelqu'un
    static final int ATTENTE_QUELQUUN = 100; // tours laissés à celui qui se tient à la place d'un bloc
    // Introuvables en survie : ils casseraient le jeu ou la partie.
    static final Pattern INTERDITS = Pattern.compile("(.*command_block|structure_(block|void)|jigsaw|test_.*block|barrier|bedrock|end_portal(_frame)?|end_gateway|nether_portal|(trial_)?spawner|vault|moving_piston|piston_head|reinforced_deepslate)");
    static final BlockFace[] FACES = { BlockFace.NORTH, BlockFace.SOUTH, BlockFace.EAST, BlockFace.WEST, BlockFace.UP, BlockFace.DOWN };

    final Cloudex plugin;
    boolean enCours;
    final Formes formes = new Formes();

    Construction(Cloudex plugin) { this.plugin = plugin; }

    void demarrer() {
        plugin.getCommand("cloudex-annuler").setExecutor((qui, commande, alias, args) -> {
            if (args.length == 1) annulerEnJeu(qui, args[0]);
            return true;
        });
    }

    record Pose(int x, int y, int z, BlockData avant, BlockData apres) {}
    record Fiche(String id, String nom, String agent, String pour, long quand, String dim, List<Pose> poses) {}

    static final class Bilan {
        int poses, pareils;
        final JsonArray proteges = new JsonArray(), genes = new JsonArray(), sansAppui = new JsonArray();
        int nProteges, nGenes, nSansAppui;
        static void noter(JsonArray l, Block b, String quoi) { if (l.size() < 20) l.add(b.getX() + " " + b.getY() + " " + b.getZ() + " " + quoi); }
        void protege(Block b) { nProteges++; noter(proteges, b, b.getType().getKey().getKey()); }
        JsonObject rendu() {
            JsonObject o = new JsonObject();
            o.addProperty("poses", poses);
            o.addProperty("pareils", pareils);
            o.addProperty("nProteges", nProteges); o.add("proteges", proteges);
            o.addProperty("nGenes", nGenes); o.add("genes", genes);
            o.addProperty("nSansAppui", nSansAppui); o.add("sansAppui", sansAppui);
            return o;
        }
    }

    // ---------- construire ----------

    // « blocs » : quatre entiers de deux octets par bloc, x y z depuis l'origine puis le numéro de palette.
    CompletableFuture<JsonObject> construire(JsonObject m) {
        if (enCours) throw new Ia.Refus("Une construction est déjà en cours sur ce serveur. Attends qu'elle soit finie.");
        World w = plugin.fermes.monde(Cloudex.texte(m, "dim"));
        if (w == null) throw new Ia.Refus("Cette dimension n'existe pas sur ce serveur.");
        List<BlockData> palette = new ArrayList<>();
        for (JsonElement e : Cloudex.tableau(m, "palette")) palette.add(lire(e.getAsString()));
        ByteBuffer b = ByteBuffer.wrap(Ia.decompresser(Cloudex.texte(m, "blocs"), BLOCS_MAX * 8)).order(ByteOrder.LITTLE_ENDIAN);
        int ox = m.get("x").getAsInt(), oy = m.get("y").getAsInt(), oz = m.get("z").getAsInt();
        int x1 = Integer.MAX_VALUE, z1 = x1, x2 = Integer.MIN_VALUE, z2 = x2;
        Map<List<Integer>, BlockData> voulus = new HashMap<>();
        while (b.remaining() >= 8) {
            int x = ox + b.getShort(), y = oy + b.getShort(), z = oz + b.getShort(), p = b.getShort();
            if (p < 0 || p >= palette.size()) throw new Ia.Refus("Blocs illisibles.");
            if (y < w.getMinHeight() || y >= w.getMaxHeight()) throw new Ia.Refus("La hauteur y " + y + " sort du monde (" + w.getMinHeight() + " à " + (w.getMaxHeight() - 1) + ").");
            voulus.put(List.of(x, y, z), palette.get(p));
            x1 = Math.min(x1, x); x2 = Math.max(x2, x); z1 = Math.min(z1, z); z2 = Math.max(z2, z);
        }
        if (voulus.isEmpty()) throw new Ia.Refus("Aucun bloc à poser.");
        if (x2 - x1 >= COTE_MAX || z2 - z1 >= COTE_MAX) throw new Ia.Refus("Trop étendu : " + COTE_MAX + " blocs de côté au plus.");
        boolean essai = Cloudex.vrai(m, "essai");
        String nom = Cloudex.texte(m, "nom"), agent = Cloudex.texte(m, "agent"), pour = Cloudex.texte(m, "pour");
        enCours = true;
        return liberer(Ia.troncons(plugin, w, x1 - 1, z1 - 1, x2 + 1, z2 + 1).thenCompose(lus -> {
            for (List<Integer> p : voulus.keySet()) if (!lus.containsKey(Chunk.getChunkKey(p.get(0) >> 4, p.get(2) >> 4)))
                throw new Ia.Refus("Cet endroit n'est pas encore généré : un joueur doit y être allé (x " + p.get(0) + ", z " + p.get(2) + ").");
            Bilan bilan = new Bilan();
            Set<Block> accroches = accroches(lus.values());
            List<Pose> poses = new ArrayList<>();
            voulus.forEach((p, d) -> {
                Block bloc = w.getBlockAt(p.get(0), p.get(1), p.get(2));
                BlockData avant = bloc.getBlockData();
                if (avant.equals(d)) bilan.pareils++;
                else if (!w.getWorldBorder().isInside(bloc.getLocation()) || protege(bloc) || accroches.contains(bloc)) bilan.protege(bloc);
                else poses.add(new Pose(p.get(0), p.get(1), p.get(2), avant, d));
            });
            if (essai || poses.isEmpty()) { bilan.poses = essai ? poses.size() : 0; return CompletableFuture.completedFuture(bilan.rendu()); }
            // Creuser de haut en bas, puis bâtir de bas en haut.
            poses.sort(Comparator.comparingInt((Pose p) -> p.apres.getMaterial().isAir() ? -100_000 - p.y : p.y).thenComparingInt(p -> p.x + p.z));
            Fiche f = new Fiche(HexFormat.of().toHexDigits(ThreadLocalRandom.current().nextInt()).substring(2), nom, agent, pour, System.currentTimeMillis(), Cloudex.dimension(w), poses);
            garder(f);
            annoncer(f, w);
            return poser(w, lus.values(), poses, bilan, false, new ArrayList<>()).thenApply(ajustes -> {
                // Ce qui est là pour finir (forme accordée, torche tombée faute de mur) : annuler y reconnaît ses blocs.
                List<Pose> toutes = new ArrayList<>();
                for (Pose p : poses) toutes.add(new Pose(p.x, p.y, p.z, p.avant, w.getBlockAt(p.x, p.y, p.z).getBlockData()));
                toutes.addAll(ajustes);
                try { garder(new Fiche(f.id, nom, agent, pour, f.quand, f.dim, toutes)); } catch (Ia.Refus e) { plugin.getLogger().warning("Construction n° " + f.id + " : fiche pas remise à jour, l'annulation peut être partielle."); }
                JsonObject o = bilan.rendu();
                o.addProperty("id", f.id);
                return o;
            });
        }));
    }

    <T> CompletableFuture<T> liberer(CompletableFuture<T> f) { return f.whenComplete((r, e) -> enCours = false); }

    static BlockData lire(String etat) {
        BlockData d;
        try { d = Bukkit.createBlockData(etat); }
        catch (IllegalArgumentException e) { throw new Ia.Refus("Bloc inconnu de cette version, ou état impossible : " + etat); }
        if (INTERDITS.matcher(d.getMaterial().getKey().getKey()).matches()) throw new Ia.Refus("Ce bloc ne se pose pas : " + etat);
        if (d instanceof Leaves f && !etat.contains("persistent=")) f.setPersistent(true);   // sinon elles tombent
        return d;
    }

    // Les blocs qui portent un cadre, un tableau ou un nœud de laisse, et ceux qu'il occupe : il tomberait avec ce qu'il contient.
    static Set<Block> accroches(Iterable<Chunk> troncons) {
        Set<Block> r = new HashSet<>();
        for (Chunk c : troncons) for (Entity e : c.getEntities()) {
            if (!(e instanceof Hanging)) continue;
            BoundingBox b = e.getBoundingBox().expand(.1);
            for (int x = (int) Math.floor(b.getMinX()); x <= Math.floor(b.getMaxX()); x++) for (int y = (int) Math.floor(b.getMinY()); y <= Math.floor(b.getMaxY()); y++) for (int z = (int) Math.floor(b.getMinZ()); z <= Math.floor(b.getMaxZ()); z++)
                r.add(e.getWorld().getBlockAt(x, y, z));
        }
        return r;
    }

    // Changé par le jeu, pas par un joueur : l'herbe pousse sur la terre, le cuivre s'oxyde, le béton prend, l'eau coule où c'était creusé.
    static boolean encore(Block b, BlockData pose) {
        return famille(b.getType()).equals(famille(pose.getMaterial())) || (b.isReplaceable() && pose.isReplaceable());
    }
    static String famille(Material m) {
        String n = m.getKey().getKey();
        return n.matches("grass_block|mycelium|podzol|dirt") ? "dirt" : n.contains("copper") ? n.replaceFirst("^(exposed|weathered|oxidized)_", "").replaceFirst("^copper$", "copper_block") : n.replaceFirst("_concrete_powder$", "_concrete");
    }

    // Ce qui contient quelque chose, ou que personne ne peut casser, reste.
    static boolean protege(Block b) {
        if (b.getType().getHardness() < 0 && !b.isLiquid()) return true;
        BlockState s = b.getState(false);
        if (!(s instanceof TileState)) return false;
        if (s instanceof DecoratedPot || (s instanceof Nameable n && n.customName() != null)) return true;   // ses tessons, son nom : perdus
        if (s instanceof Lootable l && l.getLootTable() != null) return true;
        if (s instanceof BlockInventoryHolder c) return !(c instanceof org.bukkit.block.Chest coffre ? coffre.getBlockInventory() : c.getInventory()).isEmpty();
        if (s instanceof Sign p) return Stream.of(org.bukkit.block.sign.Side.values()).flatMap(x -> p.getSide(x).lines().stream()).anyMatch(l -> !PlainTextComponentSerializer.plainText().serialize(l).isBlank());
        return !(s instanceof Bed || s instanceof Bell || s instanceof EnderChest);
    }

    // Pose tout, puis accorde les formes (barrières, vitres, escaliers) ; rend les voisins d'avant que cela a changés. « retour » : tel quel.
    // « restes » : ce qui n'a pas pu se poser.
    CompletableFuture<List<Pose>> poser(World w, Iterable<Chunk> troncons, List<Pose> poses, Bilan bilan, boolean retour, List<Pose> restes) {
        CompletableFuture<List<Pose>> fini = new CompletableFuture<>();
        for (Chunk c : troncons) c.addPluginChunkTicket(plugin);
        ArrayDeque<Pose> file = new ArrayDeque<>(poses), genes = new ArrayDeque<>();
        List<Pose> faites = new ArrayList<>();
        int parTour = Math.max(1, (poses.size() + TOURS - 1) / TOURS);
        BukkitTask[] tache = { null };
        int[] attente = { 0 };
        tache[0] = plugin.getServer().getScheduler().runTaskTimer(plugin, () -> {
            try {
                for (int i = 0; i < parTour && !file.isEmpty(); i++) {
                    Pose p = file.poll();
                    Block b = w.getBlockAt(p.x, p.y, p.z);
                    // Rempli, écrit ou changé par quelqu'un depuis.
                    boolean change = retour && !encore(b, p.apres);
                    if (change || protege(b)) { bilan.protege(b); if (!change) restes.add(p); continue; }
                    BlockData d = retour ? p.avant : p.apres;
                    if (quelquun(b, d)) { genes.add(p); continue; }
                    b.setBlockData(d, false);
                    faites.add(p);
                    bilan.poses++;
                    if (i == 0) {
                        var son = (d.getMaterial().isAir() ? p.avant : d).getSoundGroup();
                        w.playSound(b.getLocation().add(.5, .5, .5), d.getMaterial().isAir() ? son.getBreakSound() : son.getPlaceSound(), SoundCategory.BLOCKS, .6f, son.getPitch() * .8f);
                    }
                }
                if (!file.isEmpty()) return;
                if (!genes.isEmpty() && attente[0]++ < ATTENTE_QUELQUUN) { file.addAll(genes); genes.clear(); return; }
                tache[0].cancel();
                restes.addAll(genes);
                for (Pose p : genes) { bilan.nGenes++; Bilan.noter(bilan.genes, w.getBlockAt(p.x, p.y, p.z), (retour ? p.avant : p.apres).getMaterial().getKey().getKey()); }
                List<Pose> ajustes = retour ? List.of() : accorder(w, faites, bilan);
                for (Chunk c : troncons) plugin.fermes.relacher(c);
                fini.complete(ajustes);
            } catch (RuntimeException e) {
                tache[0].cancel();
                for (Chunk c : troncons) plugin.fermes.relacher(c);
                fini.completeExceptionally(e);
            }
        }, 1L, 1L);
        return fini;
    }

    static boolean quelquun(Block b, BlockData d) {
        return d.getMaterial().isCollidable() && !b.getWorld().getNearbyEntities(BoundingBox.of(b).expand(-.01), e -> e instanceof LivingEntity && !(e instanceof Player j && j.getGameMode() == org.bukkit.GameMode.SPECTATOR)).isEmpty();
    }

    List<Pose> accorder(World w, List<Pose> faites, Bilan bilan) {
        List<Pose> ajustes = new ArrayList<>();
        Set<Block> poses = new HashSet<>(), voisins = new HashSet<>();
        for (Pose p : faites) poses.add(w.getBlockAt(p.x, p.y, p.z));
        for (Block b : poses) {
            for (BlockFace f : FACES) { Block v = b.getRelative(f); if (!poses.contains(v) && w.isChunkLoaded(v.getX() >> 4, v.getZ() >> 4)) voisins.add(v); }
        }
        List<Block> ordre = new ArrayList<>(poses);
        ordre.sort(Comparator.comparingInt(Block::getY));
        for (Block b : ordre) {
            BlockData avant = b.getBlockData(), d = formes.accorder(b);
            if (d == null || d.equals(avant)) continue;
            if (d.getMaterial().isAir()) { bilan.nSansAppui++; bilan.poses--; Bilan.noter(bilan.sansAppui, b, avant.getMaterial().getKey().getKey()); }
            b.setBlockData(d, false);
        }
        for (Block b : voisins) {
            BlockData avant = b.getBlockData(), d = formes.accorder(b);
            if (d == null || d.equals(avant) || d.getMaterial() != avant.getMaterial() || b.getState(false) instanceof TileState) continue;
            b.setBlockData(d, false);
            ajustes.add(new Pose(b.getX(), b.getY(), b.getZ(), avant, d));
        }
        return ajustes;
    }

    // La forme qu'un bloc prend d'après ses voisins : le jeu la calcule, mais Paper n'en donne pas l'accès.
    final class Formes {
        Method etat, versBukkit, handle, calcul;
        java.lang.reflect.Constructor<?> position;
        boolean pret;

        Formes() {
            try {
                String craft = Bukkit.getServer().getClass().getPackageName();
                Class<?> donnees = Class.forName(craft + ".block.data.CraftBlockData"), jeu = Class.forName("net.minecraft.world.level.block.state.BlockState");
                etat = donnees.getMethod("getState");
                versBukkit = Stream.of(donnees.getMethods()).filter(x -> java.lang.reflect.Modifier.isStatic(x.getModifiers()) && x.getReturnType() == donnees && x.getParameterCount() == 1 && x.getParameterTypes()[0] == jeu).findFirst().orElseThrow();
                handle = Class.forName(craft + ".CraftWorld").getMethod("getHandle");
                calcul = Stream.of(Class.forName("net.minecraft.world.level.block.Block").getMethods()).filter(x -> x.getName().equals("updateFromNeighbourShapes") && x.getParameterCount() == 3).findFirst().orElseThrow();
                position = Class.forName("net.minecraft.core.BlockPos").getConstructor(int.class, int.class, int.class);
                pret = true;
            } catch (ReflectiveOperationException | RuntimeException e) {
                plugin.getLogger().warning("Constructions des agents : barrières et vitres ne se relieront pas seules (" + e + ").");
            }
        }

        BlockData accorder(Block b) {
            if (!pret || b.getType().isAir()) return null;
            try { return (BlockData) versBukkit.invoke(null, calcul.invoke(null, etat.invoke(b.getBlockData()), handle.invoke(b.getWorld()), position.newInstance(b.getX(), b.getY(), b.getZ()))); }
            catch (ReflectiveOperationException e) { return null; }
        }
    }

    void annoncer(Fiche f, World w) {
        Pose p = f.poses.get(f.poses.size() / 2);
        String qui = f.agent.isEmpty() ? "Une IA" : f.agent;
        plugin.getLogger().info(qui + " construit pour " + f.pour + " : « " + f.nom + " », " + f.poses.size() + " blocs vers " + p.x + " " + p.y + " " + p.z + " (" + f.dim + "), n° " + f.id + ".");
        for (Player j : plugin.getServer().getOnlinePlayers()) {
            var t = Component.text().append(Cloudex.cloudex()).append(Component.text(qui, NamedTextColor.YELLOW))
                .append(Component.text((f.pour.isEmpty() ? "" : ", pour " + f.pour) + ", construit " + f.nom + " "))
                .append(Cloudex.gris((j.getWorld() == w ? "" : Cloudex.NOMS_DIMS.getOrDefault(f.dim, "Surface") + " ") + p.x + " " + p.y + " " + p.z));
            if (peutAnnuler(j, f)) t.append(Component.text(" ")).append(Component.text("Annuler", NamedTextColor.AQUA, TextDecoration.UNDERLINED)
                .clickEvent(ClickEvent.runCommand("/cloudex-annuler " + f.id)).hoverEvent(HoverEvent.showText(Cloudex.gris("Remet les blocs d'avant"))));
            j.sendMessage(t.asComponent());
        }
    }

    // ---------- annuler ----------

    static boolean peutAnnuler(CommandSender qui, Fiche f) { return qui.isOp() || (!f.pour.isEmpty() && qui.getName().equalsIgnoreCase(f.pour)); }

    void annulerEnJeu(CommandSender qui, String id) {
        String refus = null;
        try {
            if (!peutAnnuler(qui, lireFiche(id))) refus = "Seul un opérateur, ou celui pour qui c'est construit, peut l'annuler.";
            else annuler(id, qui.getName(), true).whenComplete((o, e) -> qui.sendMessage(Cloudex.cloudex().append(Cloudex.gris(e != null ? "Pas annulé : " + e.getMessage()
                : "Annulé, " + o.get("poses").getAsInt() + " blocs remis." + (o.get("nProteges").getAsInt() > 0 ? " " + o.get("nProteges").getAsInt() + " blocs ont changé depuis et restent." : "")))));
        } catch (Ia.Refus e) { refus = e.getMessage(); }
        if (refus != null) qui.sendMessage(Cloudex.cloudex().append(Cloudex.gris(refus)));
    }

    // id vide : la dernière. « tout » : aussi celles des autres (opérateur, admin).
    CompletableFuture<JsonObject> annuler(String id, String pour, boolean tout) {
        if (enCours) throw new Ia.Refus("Une construction est encore en cours. Attends qu'elle soit finie.");
        if (id.isEmpty()) {
            for (JsonElement e : liste().getAsJsonArray("constructions"))
                if (id.isEmpty() && (tout || Cloudex.texte(e.getAsJsonObject(), "pour").equalsIgnoreCase(pour))) id = Cloudex.texte(e.getAsJsonObject(), "id");
            if (id.isEmpty()) throw new Ia.Refus("Aucune construction à annuler.");
        }
        Fiche f = lireFiche(id);
        if (!tout && !f.pour.equalsIgnoreCase(pour)) throw new Ia.Refus("Cette construction est celle de " + (f.pour.isEmpty() ? "quelqu'un d'autre" : f.pour) + ". L'admin du serveur, ou un opérateur en jeu, peut l'annuler.");
        World w = plugin.fermes.monde(f.dim);
        if (w == null) throw new Ia.Refus("Sa dimension n'est plus ouverte sur ce serveur.");
        List<Pose> poses = new ArrayList<>(f.poses);
        java.util.Collections.reverse(poses);
        int x1 = poses.stream().mapToInt(Pose::x).min().orElse(0), x2 = poses.stream().mapToInt(Pose::x).max().orElse(0);
        int z1 = poses.stream().mapToInt(Pose::z).min().orElse(0), z2 = poses.stream().mapToInt(Pose::z).max().orElse(0);
        plugin.getLogger().info("Construction n° " + f.id + " (« " + f.nom + " ») annulée" + (pour.isEmpty() ? "" : " par " + pour) + ".");
        enCours = true;
        return liberer(Ia.troncons(plugin, w, x1 - 1, z1 - 1, x2 + 1, z2 + 1).thenCompose(lus -> {
            Bilan bilan = new Bilan();
            // Déjà comme avant : pas eu le temps d'être posé, ou retiré faute d'appui.
            poses.removeIf(p -> { boolean deja = w.getBlockAt(p.x, p.y, p.z).getBlockData().equals(p.avant) || (p.avant.getMaterial().isAir() && w.getBlockAt(p.x, p.y, p.z).getType().isAir()); if (deja) bilan.pareils++; return deja; });
            List<Pose> restes = new ArrayList<>();
            Set<Block> accroches = accroches(lus.values());
            poses.removeIf(p -> { Block b = w.getBlockAt(p.x, p.y, p.z); boolean tenu = accroches.contains(b); if (tenu) { bilan.protege(b); restes.add(p); } return tenu; });
            return poser(w, lus.values(), poses, bilan, true, restes).thenApply(x -> {
                // Pas remis (quelqu'un à cette place, coffre rempli) : encore annulable. Rien n'a bougé cette fois : abandonné, sauf si quelqu'un gêne.
                boolean garde = !restes.isEmpty() && (bilan.poses > 0 || bilan.nGenes > 0);
                try { if (garde) garder(new Fiche(f.id, f.nom, f.agent, f.pour, f.quand, f.dim, restes)); else Files.deleteIfExists(chemin(f)); } catch (IOException e) { plugin.getLogger().warning("Fiche de construction pas effacée : " + e); }
                JsonObject o = bilan.rendu();
                o.addProperty("reste", garde ? restes.size() : 0);
                o.addProperty("id", f.id);
                o.addProperty("nom", f.nom);
                return o;
            });
        }));
    }

    // ---------- fiches ----------

    Path dossier() { return plugin.getDataFolder().toPath().resolve("constructions"); }
    Path chemin(Fiche f) { return dossier().resolve(f.quand + "-" + f.id + ".json"); }

    // De la plus ancienne à la plus récente.
    List<Path> fichiers() {
        try (Stream<Path> l = Files.list(dossier())) { return l.filter(p -> p.getFileName().toString().matches("\\d+-[0-9a-f]{6}\\.json")).sorted(Comparator.comparing(p -> p.getFileName().toString())).toList(); }
        catch (IOException e) { return List.of(); }
    }

    void garder(Fiche f) {
        Map<String, Integer> numeros = new HashMap<>();
        JsonArray palette = new JsonArray();
        Pose o = f.poses.get(0);
        ByteBuffer b = ByteBuffer.allocate(f.poses.size() * 10).order(ByteOrder.LITTLE_ENDIAN);
        for (Pose p : f.poses) {
            b.putShort((short) (p.x - o.x)).putShort((short) (p.y - o.y)).putShort((short) (p.z - o.z));
            for (BlockData d : List.of(p.avant, p.apres)) b.putShort((short) (int) numeros.computeIfAbsent(d.getAsString(), t -> { palette.add(t); return palette.size() - 1; }));
        }
        JsonObject j = new JsonObject();
        j.addProperty("id", f.id); j.addProperty("nom", f.nom); j.addProperty("agent", f.agent); j.addProperty("pour", f.pour); j.addProperty("quand", f.quand); j.addProperty("dim", f.dim);
        j.addProperty("n", f.poses.size()); j.addProperty("x", o.x); j.addProperty("y", o.y); j.addProperty("z", o.z);
        j.add("palette", palette);
        j.addProperty("blocs", Ia.compresser(b.array()));
        try {
            Files.createDirectories(dossier());
            Files.writeString(chemin(f), j.toString());
            List<Path> l = fichiers();
            for (Path p : l.subList(0, Math.max(0, l.size() - GARDEES))) Files.deleteIfExists(p);
        } catch (IOException e) { throw new Ia.Refus("Impossible de noter les blocs d'avant : rien n'est construit (" + e.getMessage() + ")."); }
    }

    Fiche lireFiche(String id) {
        for (Path p : fichiers()) {
            if (!p.getFileName().toString().endsWith("-" + id + ".json")) continue;
            try {
                JsonObject j = JsonParser.parseString(Files.readString(p)).getAsJsonObject();
                List<BlockData> palette = new ArrayList<>();
                for (JsonElement e : j.getAsJsonArray("palette")) palette.add(Bukkit.createBlockData(e.getAsString()));
                ByteBuffer b = ByteBuffer.wrap(Ia.decompresser(Cloudex.texte(j, "blocs"), BLOCS_MAX * 80)).order(ByteOrder.LITTLE_ENDIAN);
                List<Pose> poses = new ArrayList<>();
                int x = j.get("x").getAsInt(), y = j.get("y").getAsInt(), z = j.get("z").getAsInt();
                while (b.remaining() >= 10) poses.add(new Pose(x + b.getShort(), y + b.getShort(), z + b.getShort(), palette.get(b.getShort()), palette.get(b.getShort())));
                return new Fiche(id, Cloudex.texte(j, "nom"), Cloudex.texte(j, "agent"), Cloudex.texte(j, "pour"), j.get("quand").getAsLong(), Cloudex.texte(j, "dim"), poses);
            } catch (IOException | RuntimeException e) { throw new Ia.Refus("Cette construction ne se relit pas : " + e.getMessage()); }
        }
        throw new Ia.Refus("Construction inconnue, ou trop ancienne pour être annulée (les " + GARDEES + " dernières restent).");
    }

    JsonObject liste() {
        JsonArray l = new JsonArray();
        for (Path p : fichiers().reversed()) {
            try {
                JsonObject j = JsonParser.parseString(Files.readString(p)).getAsJsonObject();
                j.remove("palette"); j.remove("blocs");
                l.add(j);
            } catch (IOException | RuntimeException e) { plugin.getLogger().warning("Fiche de construction illisible : " + p.getFileName()); }
        }
        JsonObject o = new JsonObject();
        o.add("constructions", l);
        return o;
    }
}
