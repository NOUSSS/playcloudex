import java.io.ByteArrayOutputStream;
import java.io.DataInputStream;
import java.io.EOFException;
import java.io.FileInputStream;
import java.io.FilterInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.Inet6Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.time.LocalTime;
import java.time.format.DateTimeFormatter;
import java.util.HashMap;
import java.util.HexFormat;
import java.util.Locale;
import java.util.Map;
import java.util.Properties;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.Semaphore;
import java.util.concurrent.atomic.AtomicLong;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

// La garde à l'entrée d'un serveur Fabric ou NeoForge (sur Paper, c'est le plugin Cloudex). Un agent de Java,
// et pas un mod, qui serait à refaire à chaque version du jeu : il écoute à la place du serveur
// (0.0.0.0:25005), lit le pseudo que le client envoie en clair, interroge le Worker (/direct/entree), puis
// relie le joueur au serveur, sur 127.0.0.1. Dans le même programme, l'accord de Windows donné à Java suffit.
// Arguments : <adresse>:<port écouté>:<port du serveur>. Mêmes variables CLOUDEX_* que le plugin.
public final class Garde {
    static final int PAQUET_MAX = 4096;                       // poignée de main et début de connexion : quelques centaines d'octets
    static final int ATTENTE_PREMIERS_PAQUETS = 15000;   // en tout, pas par lecture ; pareil ensuite pour l'état du serveur
    static final long MEMOIRE_ENTREES = 7L * 24 * 3600 * 1000;
    static final int CONNEXIONS_MAX = 300;                    // toutes ensemble, sans celles de la maison
    static final int CONNEXIONS_PAR_IP = 20;                  // en IPv6, par box (/64)
    static final int ESSAIS_PAR_IP = 20, ECART_ESSAIS = 5000; // questions au Worker : 20 d'affilée, puis une toutes les 5 s

    static final String worker = System.getenv("CLOUDEX_WORKER"),
        serveur = System.getenv("CLOUDEX_SERVEUR"), nom = System.getenv("CLOUDEX_NOM");
    static volatile String code = System.getenv("CLOUDEX_CODE");
    // Pseudo + IP déjà entrés : si le Worker ne répond pas, ils passent quand même (comme le plugin).
    static final Map<String, Long> entres = new ConcurrentHashMap<>();
    static final Map<String, Integer> parIp = new ConcurrentHashMap<>();
    static final Map<String, Long> essais = new HashMap<>();
    static final Semaphore places = new Semaphore(CONNEXIONS_MAX);
    static HttpClient http;
    static int portServeur;

    public static void premain(String arguments) {
        String[] a = arguments.split(":");
        portServeur = Integer.parseInt(a[2]);
        try {
            ServerSocket ecoute = new ServerSocket();
            ecoute.bind(new InetSocketAddress(a[0], Integer.parseInt(a[1])), 100);
            Thread.ofPlatform().daemon().name("Cloudex garde").start(() -> accueillir(ecoute));
            // L'appli attend cette ligne avant d'ouvrir le serveur à Internet, comme celle du plugin.
            if (pret()) dire("INFO", "Garde de la connexion directe active.");
        } catch (Exception e) {
            dire("ERROR", "Garde pas démarrée : " + e.getMessage());
        }
    }

    // Lancée à part, quand le jeu tourne avec un autre Java (Java21, Modpacks.cs).
    public static void main(String[] arguments) throws InterruptedException {
        premain(arguments[0]);
        Thread.currentThread().join();
    }

    static boolean pret() {
        return worker != null && code != null && serveur != null && !worker.isBlank() && !code.isBlank() && !serveur.isBlank();
    }

    static void dire(String niveau, String texte) {
        System.out.println("[" + LocalTime.now().format(DateTimeFormatter.ofPattern("HH:mm:ss")) + " " + niveau + "]: [Cloudex] " + texte);
    }

    static void accueillir(ServerSocket ecoute) {
        while (true) {
            Socket s = null;
            try {
                s = ecoute.accept();
                Socket joueur = s;
                boolean local = local(joueur.getInetAddress());
                String box = local ? null : box(joueur.getInetAddress());
                if (!local && !places.tryAcquire()) { joueur.close(); continue; }
                if (!local && parIp.merge(box, 1, Integer::sum) > CONNEXIONS_PAR_IP) { finir(joueur, box); continue; }
                Thread.ofVirtual().start(() -> {
                    try { recevoir(joueur, box); }
                    catch (IOException e) { }   // parti, ou pas un client de Minecraft
                    catch (RuntimeException e) { dire("WARN", "Connexion coupée : " + e); }
                    finally { finir(joueur, box); }
                });
            } catch (IOException e) {
                if (ecoute.isClosed()) return;
                fermer(s);
                try { Thread.sleep(100); } catch (InterruptedException i) { return; }
            }
        }
    }

    static void finir(Socket s, String box) {
        fermer(s);
        if (box == null) return;
        parIp.computeIfPresent(box, (k, n) -> n <= 1 ? null : n - 1);
        places.release();
    }

    static void fermer(Socket s) {
        try { if (s != null) s.close(); } catch (IOException e) { }
    }

    // Lit jusqu'à une heure limite : un client lent ne garde pas sa place octet par octet.
    static InputStream jusqua(Socket s, int ms) throws IOException {
        long fin = System.nanoTime() + ms * 1_000_000L;
        return new FilterInputStream(s.getInputStream()) {
            void reste() throws IOException {
                long r = (fin - System.nanoTime()) / 1_000_000;
                if (r <= 0) throw new SocketTimeoutException();
                s.setSoTimeout((int) r);
            }
            @Override public int read() throws IOException { reste(); return in.read(); }
            @Override public int read(byte[] b, int d, int n) throws IOException { reste(); return in.read(b, d, n); }
        };
    }

    // box : null pour une connexion de ce PC ou de la maison.
    static void recevoir(Socket joueur, String box) throws IOException {
        joueur.setTcpNoDelay(true);
        // Tout ce qui est lu ici est rendu au serveur tel quel.
        ByteArrayOutputStream lus = new ByteArrayOutputStream();
        DataInputStream entree = new DataInputStream(jusqua(joueur, ATTENTE_PREMIERS_PAQUETS));
        // Rien ne passe sans cette lecture, le « ping » d'avant la 1.7 (0xFE) non plus : 0xFE commence aussi une longueur.
        Paquet main = new Paquet(paquet(entree, lus));
        if (main.varint() != 0) return;
        main.varint();                                    // version du jeu
        String tape = main.texte(1024);
        main.pos += 2;                                    // port tapé
        int suite = main.varint();
        String entre;                                     // sa ligne dans « entres »
        if (suite == 2 || suite == 3) {                   // connexion, ou transfert depuis un autre serveur
            Paquet debut = new Paquet(paquet(entree, lus));
            if (debut.varint() != 0) return;
            String pseudo = debut.texte(64);
            // Fabric et NeoForge ajoutent leur marque à l'adresse tapée, après un zéro.
            int zero = tape.indexOf('\0');
            String ip = ip(joueur.getInetAddress());
            entre = cle(pseudo, ip);
            if (box != null && pret() && tropDEssais(box)) { refuser(joueur, message(new Refus("erreur"))); return; }
            Refus refus = box == null || !pret() ? null : verifier(pseudo, ip, zero < 0 ? tape : tape.substring(0, zero));
            if (refus != null) {
                dire("INFO", (pseudo.matches("[A-Za-z0-9_.]{1,17}") ? pseudo : "Un joueur") + " n'est pas entré : " + (refus.titre == null ? refus.raison : refus.titre) + ".");
                refuser(joueur, message(refus));
                return;
            }
        } else if (suite == 1) entre = null;
        else return;
        // L'état du serveur se demande en deux messages ; une partie, elle, peut rester muette.
        joueur.setSoTimeout(0);
        InputStream duJoueur = suite == 1 ? jusqua(joueur, ATTENTE_PREMIERS_PAQUETS) : joueur.getInputStream();
        AtomicLong actif = new AtomicLong();              // dernier signe du joueur ; 0 : parti
        try (Socket jeu = new Socket()) {
            jeu.setTcpNoDelay(true);
            jeu.connect(new InetSocketAddress("127.0.0.1", portServeur), 5000);
            jeu.getOutputStream().write(lus.toByteArray());
            InputStream duJeu = jeu.getInputStream();
            Thread retour = Thread.ofVirtual().start(() -> {
                boolean serveur = passer(jeu, duJeu, joueur, null);
                // Le serveur coupe un joueur encore actif : expulsé ou banni, son entrée d'avant ne compte plus.
                if (serveur && entre != null && System.currentTimeMillis() - actif.get() < 5000) entres.remove(entre);
                // Le serveur a fini : un client qui ne ferme jamais garderait sa place.
                try { Thread.sleep(3000); } catch (InterruptedException e) { }
                fermer(joueur);
            });
            passer(joueur, duJoueur, jeu, actif);
            retour.interrupt();
            retour.join();
        } catch (InterruptedException e) { }
    }

    // D'un bout à l'autre, jusqu'à ce que l'un des deux ferme : l'autre est alors fermé aussi.
    // Vrai : c'est « de » qui a fini, pas « vers » qui ne prend plus.
    static boolean passer(Socket de, InputStream entree, Socket vers, AtomicLong actif) {
        byte[] tampon = new byte[32768];
        boolean lecture = true;
        try {
            OutputStream sortie = vers.getOutputStream();
            for (int n; (n = entree.read(tampon)) > 0; lecture = true) {
                if (actif != null) actif.set(System.currentTimeMillis());
                lecture = false;
                sortie.write(tampon, 0, n);
            }
            if (actif != null) actif.set(0);
            // Ce qui est déjà parti (« Vous avez été expulsé ») doit arriver avant la fermeture.
            vers.shutdownOutput();
        } catch (IOException e) {
            if (actif != null) actif.set(0);
            fermer(vers);
            fermer(de);
        }
        return lecture;
    }

    // ---------- paquets de Minecraft : longueur, numéro, contenu ----------

    static byte[] paquet(DataInputStream entree, ByteArrayOutputStream lus) throws IOException {
        int taille = 0, o = entree.readUnsignedByte();
        for (int i = 0; ; i++) {
            lus.write(o);
            taille |= (o & 0x7F) << (7 * i);
            if ((o & 0x80) == 0) break;
            if (i == 2) throw new IOException("longueur");
            o = entree.readUnsignedByte();
        }
        if (taille < 1 || taille > PAQUET_MAX) throw new IOException("longueur");
        byte[] contenu = new byte[taille];
        entree.readFully(contenu);
        lus.write(contenu);
        return contenu;
    }

    static final class Paquet {
        final byte[] o;
        int pos;
        Paquet(byte[] o) { this.o = o; }

        int varint() throws IOException {
            int v = 0;
            for (int i = 0; i < 5; i++) {
                if (pos >= o.length) throw new EOFException();
                byte b = o[pos++];
                v |= (b & 0x7F) << (7 * i);
                if ((b & 0x80) == 0) return v;
            }
            throw new IOException("nombre");
        }

        String texte(int max) throws IOException {
            int n = varint();
            if (n < 0 || n > max || n > o.length - pos) throw new IOException("texte");
            String t = new String(o, pos, n, StandardCharsets.UTF_8);
            pos += n;
            return t;
        }
    }

    static void refuser(Socket joueur, String message) throws IOException {
        byte[] texte = message.getBytes(StandardCharsets.UTF_8);
        ByteArrayOutputStream corps = new ByteArrayOutputStream(), paquet = new ByteArrayOutputStream();
        corps.write(0);
        varint(corps, texte.length);
        corps.write(texte);
        varint(paquet, corps.size());
        paquet.write(corps.toByteArray());
        joueur.getOutputStream().write(paquet.toByteArray());
        joueur.shutdownOutput();
        // Que le message soit lu avant la fermeture : le client ferme le premier.
        joueur.setSoTimeout(3000);
        joueur.getInputStream().read(new byte[256]);
    }

    static void varint(ByteArrayOutputStream s, int v) {
        for (; (v & ~0x7F) != 0; v >>>= 7) s.write((v & 0x7F) | 0x80);
        s.write(v);
    }

    // ---------- qui peut entrer : mêmes règles et mêmes messages que le plugin (Cloudex.java) ----------

    static boolean local(InetAddress a) {
        return a.isLoopbackAddress() || a.isSiteLocalAddress() || a.isLinkLocalAddress() || a.isAnyLocalAddress()
            || a instanceof Inet6Address && (a.getAddress()[0] & 0xfe) == 0xfc;
    }

    static String ip(InetAddress a) { return a.getHostAddress().replaceAll("%.*$", ""); }

    static String cle(String pseudo, String ip) { return pseudo.toLowerCase(Locale.ROOT) + "|" + ip; }

    // Une box : son adresse, ou son /64 en IPv6 (comme prefixeIp du Worker).
    static String box(InetAddress a) { return a instanceof Inet6Address ? HexFormat.of().formatHex(a.getAddress(), 0, 8) : ip(a); }

    static boolean tropDEssais(String box) {
        long t = System.nanoTime() / 1_000_000;
        synchronized (essais) {
            essais.values().removeIf(x -> x <= t);
            long j = essais.getOrDefault(box, t) + ECART_ESSAIS;
            if (j - t > (long) ECART_ESSAIS * ESSAIS_PAR_IP) return true;
            essais.put(box, j);
            return false;
        }
    }

    // titre, texte, faire : rédigés par le Worker (messageEntree) ; null quand il ne répond pas, ou s'il est plus ancien.
    record Refus(String raison, String titre, String texte, String faire) {
        Refus(String raison) { this(raison, null, null, null); }
    }

    // Null : il entre.
    static Refus verifier(String pseudo, String ip, String tape) {
        if (!pseudo.matches("[A-Za-z0-9_]{1,16}")) return new Refus("refuse");
        String cle = cle(pseudo, ip);
        try {
            String corps = "{\"pseudo\":" + json(pseudo) + ",\"ip\":" + json(ip) + ",\"nom\":" + json(tape) + ",\"verifie\":" + comptesVerifies + "}";
            HttpResponse<String> r = demanderEntree(corps);
            if (r.statusCode() == 401 && reprendreCode()) r = demanderEntree(corps);
            // Un refus, ou un code qui n'a plus cours, n'est pas une panne : l'entrée d'avant ne compte plus.
            if (r.statusCode() == 401) entres.clear();
            if (r.statusCode() == 200 && r.body().matches("(?s).*\"entre\"\\s*:\\s*true.*")) {
                // « provisoire » : le Worker n'avait pas encore la liste.
                if (!r.body().contains("\"provisoire\"")) entres.put(cle, System.currentTimeMillis());
                return null;
            }
            Matcher m = Pattern.compile("\"raison\"\\s*:\\s*\"([a-z-]+)\"").matcher(r.body());
            if (r.statusCode() >= 500 || !m.find()) throw new IOException("réponse " + r.statusCode());
            entres.remove(cle);
            return new Refus(m.group(1), champ(r.body(), "titre"), champ(r.body(), "texte"), champ(r.body(), "faire"));
        } catch (Exception e) {
            Long avant = entres.get(cle);
            if (avant != null && System.currentTimeMillis() - avant < MEMOIRE_ENTREES) return null;
            dire("WARN", "Connexion de " + pseudo + " pas vérifiée : " + e.getMessage());
            return new Refus("erreur");
        }
    }

    static HttpResponse<String> demanderEntree(String corps) throws IOException, InterruptedException {
        return client().send(HttpRequest.newBuilder(URI.create(worker.replaceAll("/+$", "") + "/direct/entree"))
            .timeout(Duration.ofSeconds(8)).header("User-Agent", "cloudex-plugin/1").header("X-Code", code).header("X-Salon", serveur)
            .header("content-type", "application/json").POST(HttpRequest.BodyPublishers.ofString(corps)).build(), HttpResponse.BodyHandlers.ofString());
    }

    // Le code change pendant que le serveur tourne : l'appli range le nouveau dans ce fichier, hors du monde. Vrai : code repris.
    static boolean reprendreCode() {
        String f = System.getenv("CLOUDEX_CODE_FICHIER");
        if (f == null || f.isBlank()) return false;
        try {
            String neuf = java.nio.file.Files.readString(java.nio.file.Path.of(f)).trim();
            if (neuf.isEmpty() || neuf.equals(code)) return false;
            code = neuf;
            return true;
        } catch (IOException e) { return false; }
    }

    // Lu une fois, au lancement : l'appli change ce fichier en marche, le serveur ne le suit qu'au démarrage suivant.
    // La ligne manque : true, comme pour le serveur.
    static final boolean comptesVerifies = lireComptesVerifies();
    static boolean lireComptesVerifies() {
        Properties p = new Properties();
        try (InputStream f = new FileInputStream("server.properties")) { p.load(f); } catch (IOException e) { }
        return !"false".equalsIgnoreCase(p.getProperty("online-mode", "true").trim());
    }

    // Un texte de la réponse du Worker, déjà échappé pour JSON : rendu tel quel, il repart dans le message.
    static String champ(String corps, String cle) {
        Matcher m = Pattern.compile("\"" + cle + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").matcher(corps);
        return m.find() ? m.group(1) : null;
    }

    // Au premier joueur seulement : le chargement du serveur ne l'attend pas.
    static synchronized HttpClient client() {
        if (http == null) http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(8)).build();
        return http;
    }

    static String message(Refus r) {
        if (r.titre != null && r.texte != null && r.faire != null)
            return "{\"text\":\"\",\"extra\":[{\"text\":\"" + r.titre + "\",\"color\":\"yellow\"},{\"text\":\"\\n\\n" + r.texte + "\"},{\"text\":\"\\n\\n" + r.faire + "\",\"color\":\"green\"}]}";
        String n = nom == null ? serveur : nom, titre = n, suite;
        switch (r.raison) {
            case "refuse": suite = "Tu ne peux pas rejoindre ce serveur."; break;
            case "erreur": suite = "Impossible de vérifier ta connexion pour le moment.\nRéessaie dans une minute."; break;
            case "plein": suite = "Trop de nouveaux joueurs depuis ta connexion aujourd'hui.\nRéessaie demain."; break;
            case "adresse": suite = "Connecte-toi avec l'adresse du serveur\n(celle que tes potes t'ont donnée)."; break;
            default:
                titre = "Ce pseudo est déjà pris sur " + n;
                suite = "Un joueur de ce serveur joue déjà avec ce pseudo, depuis une autre connexion."
                    + "\n\nC'est toi ? Ouvre l'appli Cloudex sur cette connexion,\navec le code du serveur, puis reconnecte-toi.";
        }
        return "{\"text\":\"\",\"extra\":[{\"text\":" + json(titre) + ",\"color\":\"yellow\"},{\"text\":" + json("\n\n" + suite) + "}]}";
    }

    static String json(String t) {
        StringBuilder s = new StringBuilder("\"");
        for (char c : t.toCharArray())
            if (c == '"' || c == '\\') s.append('\\').append(c);
            else if (c < 32 || c > 126) s.append(String.format("\\u%04x", (int) c));
            else s.append(c);
        return s.append('"').toString();
    }
}
