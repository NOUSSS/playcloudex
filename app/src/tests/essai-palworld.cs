// Essai de Palworld.Installer quand le serveur dédié est déjà là : Steam muet ne doit pas retenir le
// lancement. SteamCMD est un petit script sh. Linux seulement, dans un dossier à part avec une copie de
// Cloudex.exe : mono essai-palworld.exe Avec le vrai SteamCMD : mono essai-palworld.exe <dossier de
// steamcmd.sh> (dit ce que l'appli en comprend).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

class EssaiPalworld : EssaiCommun
{
    static string appels, manifeste, steamcmd;
    static MethodInfo installer;
    static readonly List<string> journal = new List<string>();

    static void Script(string corps)
    {
        File.WriteAllText(steamcmd, "#!/bin/sh\necho \"$*\" >> '" + appels + "'\n" + corps + "\n", new UTF8Encoding(false));
        Process.Start("chmod", "+x '" + steamcmd + "'").WaitForExit();
        File.Delete(appels);
    }

    static void Installee(string version, string etat)
    {
        File.WriteAllText(manifeste, "\"AppState\"\n{\n\t\"appid\"\t\t\"2394010\"\n\t\"StateFlags\"\t\t\"" + etat + "\"\n\t\"buildid\"\t\t\"" + version + "\"\n\t\"TargetBuildID\"\t\t\"0\"\n}\n");
    }

    // Secondes prises, ou -1 si l'appel n'a pas fini en « max » secondes ; l'erreur levée dans « erreur ».
    static double Lancer(int max, out string erreur)
    {
        string e = null;
        journal.Clear();
        Action<string> noter = l => { lock (journal) journal.Add(l); };
        Action<string, long, long> progression = (t, f, n) => { };
        var fil = new Thread(() => { try { installer.Invoke(null, new object[] { noter, progression }); } catch (TargetInvocationException ex) { e = ex.InnerException.Message; } });
        fil.IsBackground = true;
        var duree = Stopwatch.StartNew();
        fil.Start();
        bool fini = fil.Join(max * 1000);
        erreur = e;
        return fini ? duree.Elapsed.TotalSeconds : -1;
    }

    static string Vu(double s, string erreur)
    {
        lock (journal) return s + " s, erreur " + erreur + ", journal : " + string.Join(" | ", journal.ToArray());
    }

    // Un faux serveur de Steam : /annuaire donne ses adresses, tout autre chemin ouvre un WebSocket. « panne » dit comment il
    // se conduit ; « saturés » : combien de serveurs refusent avant qu'un accepte.
    static string panne = "";
    static int satures;

    static byte[] Champ(int n, byte[] o) { return new[] { (byte)(n << 3 | 2), (byte)(o.Length & 127 | 128), (byte)(o.Length >> 7) }.Concat(o).ToArray(); }
    static byte[] Message(uint type, byte[] entete, byte[] corps) { return BitConverter.GetBytes(type | 0x80000000).Concat(BitConverter.GetBytes(entete.Length)).Concat(entete).Concat(corps).ToArray(); }

    static byte[] Lus(Stream s, int n)
    {
        var o = new byte[n];
        for (int i = 0, lu; i < n; i += lu) if ((lu = s.Read(o, i, n - i)) == 0) throw new IOException();
        return o;
    }

    // Le type du message que l'appli vient d'envoyer.
    static uint Recu(Stream s)
    {
        int n = Lus(s, 2)[1] & 127;
        if (n == 126) { var t = Lus(s, 2); n = t[0] << 8 | t[1]; }
        byte[] cle = Lus(s, 4), o = Lus(s, n);
        return BitConverter.ToUInt32(o.Select((b, i) => (byte)(b ^ cle[i % 4])).ToArray(), 0) & 0x7fffffff;
    }

    static void Dire(Stream s, byte[] o)
    {
        s.Write(new byte[] { 0x82, 126, (byte)(o.Length >> 8), (byte)o.Length }.Concat(o).ToArray(), 0, o.Length + 4);
    }

    static void Servir(TcpClient c)
    {
        using (c)
            try
            {
                var s = c.GetStream();
                string demande = "";
                while (!demande.EndsWith("\r\n\r\n")) demande += (char)Lus(s, 1)[0];
                Action<string> texte = t => { var o = Encoding.ASCII.GetBytes(t); s.Write(o, 0, o.Length); };
                if (demande.StartsWith("GET /annuaire"))
                {
                    const string SERVEURS = "{\"response\":{\"serverlist\":[{\"endpoint\":\"a:443\"},{\"endpoint\":\"b:27018\"},{\"endpoint\":\"c:443\"}]}}";
                    texte("HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: " + SERVEURS.Length + "\r\n\r\n" + SERVEURS);
                    return;
                }
                string cle = demande.Split('\n').First(l => l.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':')[1].Trim();
                using (var h = SHA1.Create()) cle = Convert.ToBase64String(h.ComputeHash(Encoding.ASCII.GetBytes(cle + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                texte("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + cle + "\r\n\r\n");
                while (true)
                {
                    uint type = Recu(s);
                    if (panne == "coupe la ligne") return;
                    if (panne == "ne dit rien") continue;
                    if (panne == "répond n'importe quoi") { Dire(s, Enumerable.Repeat((byte)255, 40).ToArray()); continue; }
                    if (type == 5514) Dire(s, Message(751, new byte[] { 0x09, 1, 2, 3, 4, 5, 6, 7, 8, 0x10, 42 }, new byte[] { 8, (byte)(panne == "refuse la connexion" || satures-- > 0 ? 48 : 1) }));
                    if (type != 8903) continue;
                    // Numéro 2394010 en varint. Groupé et compressé, comme Steam peut le faire.
                    byte[] fiche = new byte[] { 8, 0x9a, 0x8f, 0x92, 1 }.Concat(Champ(5, Encoding.UTF8.GetBytes(panne == "change de forme" ? "\"2394010\"{}" : "\"2394010\"{\"depots\"{\"branches\"{\"public\"{\"buildid\"\"200\"}}}}\0"))).ToArray();
                    byte[] reponse = Message(8904, new byte[0], panne == "ne connaît pas le jeu" ? new byte[] { 0x10, 5 } : Champ(1, fiche)), dedans = BitConverter.GetBytes(reponse.Length).Concat(reponse).ToArray();
                    var gz = new MemoryStream();
                    using (var z = new GZipStream(gz, CompressionMode.Compress)) z.Write(dedans, 0, dedans.Length);
                    Dire(s, Message(1, new byte[0], new[] { (byte)8, (byte)(dedans.Length & 127 | 128), (byte)(dedans.Length >> 7) }.Concat(Champ(2, gz.ToArray())).ToArray()));
                }
            }
            catch (IOException) { }
    }

    static bool SteamCmdLance() { return File.Exists(appels); }
    static bool MiseAJourDemandee() { return File.Exists(appels) && File.ReadAllText(appels).Contains("+app_update"); }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string racine = AppDomain.CurrentDomain.BaseDirectory;
        var type = Assembly.LoadFrom(Path.Combine(racine, "Cloudex.exe")).GetType("Cloudex.Palworld");
        installer = type.GetMethod("Installer");
        steamcmd = (string)type.GetField("SteamCmd").GetValue(null);
        string exe = (string)type.GetField("Exe").GetValue(null), dossier = (string)type.GetField("Dossier").GetValue(null);
        appels = Path.Combine(racine, "appels.txt");
        manifeste = Path.Combine(Path.Combine(dossier, "steamapps"), "appmanifest_2394010.acf");
        Directory.CreateDirectory(Path.GetDirectoryName(steamcmd));
        Directory.CreateDirectory(Path.GetDirectoryName(manifeste));
        File.WriteAllText(exe, "");
        string erreur;
        double s;

        if (args.Length == 1)
        {
            Script("cd '" + args[0] + "' && exec ./steamcmd.sh \"$@\"");
            Installee("0", "4");
            var derniere = type.GetMethod("DerniereVersion", BindingFlags.NonPublic | BindingFlags.Static);
            Action<string> noter = Console.WriteLine;
            var p = new object[] { noter, false };
            var duree = Stopwatch.StartNew();
            Console.WriteLine("Version chez Steam : " + derniere.Invoke(null, p) + ", répondu : " + p[1] + ", " + duree.Elapsed.TotalSeconds + " s");
            return 0;
        }

        type.GetField("SecondesVersion", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, 2);
        // D'abord sans l'accès direct : SteamCMD décide seul.
        var directe = type.Assembly.GetType("Cloudex.FicheSteam");
        Action<string, object> regler = (champ, v) => directe.GetField(champ, BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, v);
        regler("Annuaire", "http://127.0.0.1:1/annuaire");
        // Forme relevée sur le vrai SteamCMD (les depots, avec leur propre « public », viennent avant).
        const string INFOS = "printf '\"2394010\"\\n{\\n\\t\"depots\"\\n\\t{\\n\\t\\t\"1004\"\\n\\t\\t{\\n\\t\\t\\t\"manifests\"\\n\\t\\t\\t{\\n\\t\\t\\t\\t\"public\"\\n\\t\\t\\t\\t{\\n\\t\\t\\t\\t\\t\"gid\"\\t\\t\"76043\"\\n\\t\\t\\t\\t}\\n\\t\\t\\t}\\n\\t\\t}\\n"
            + "\\t\\t\"branches\"\\n\\t\\t{\\n\\t\\t\\t\"public\"\\n\\t\\t\\t{\\n\\t\\t\\t\\t\"buildid\"\\t\\t\"200\"\\n\\t\\t\\t}\\n\\t\\t}\\n\\t}\\n}\\n'";
        const string REPOND = "case \"$*\" in *app_info_print*) " + INFOS + ";; *) echo \"Success! App '2394010' fully installed.\";; esac";

        Installee("100", "4");
        Script("exec sleep 60");
        s = Lancer(12, out erreur);
        Cas("Steam muet : le serveur installé se lance quand même, vite", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Script("while true; do echo 'Retrying...'; sleep 1; done");
        s = Lancer(12, out erreur);
        Cas("Steam injoignable, SteamCMD qui réessaie sans fin : pareil", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Script("echo 'FAILED (No Connection)'; exit 5");
        s = Lancer(12, out erreur);
        Cas("Steam refuse la connexion : pareil", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Script("cd '" + Path.GetDirectoryName(steamcmd) + "'; case \"$*\" in *app_info_print*) mkdir -p package; echo un > package/tmp$$; sleep 3; " + INFOS + ";; *) echo \"Success! App '2394010' fully installed.\";; esac");
        s = Lancer(20, out erreur);
        Cas("SteamCMD se met à jour lentement : on le laisse finir", s >= 0 && erreur == null && MiseAJourDemandee(), Vu(s, erreur));

        Script(REPOND);
        s = Lancer(12, out erreur);
        Cas("nouvelle version : elle s'installe", s >= 0 && erreur == null && MiseAJourDemandee(), Vu(s, erreur));

        Installee("200", "4");
        Script(REPOND);
        s = Lancer(12, out erreur);
        Cas("déjà à jour : rien ne se télécharge", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Installee("200", "1026");
        Script(REPOND);
        s = Lancer(12, out erreur);
        Cas("mise à jour restée en plan : elle reprend", s >= 0 && erreur == null && MiseAJourDemandee(), Vu(s, erreur));

        var faux = new TcpListener(IPAddress.Loopback, 0);
        faux.Start();
        var accueil = new Thread(() => { while (true) { var c = faux.AcceptTcpClient(); new Thread(() => Servir(c)) { IsBackground = true }.Start(); } });
        accueil.IsBackground = true;
        accueil.Start();
        string hote = "127.0.0.1:" + ((IPEndPoint)faux.LocalEndpoint).Port;
        regler("Annuaire", "http://" + hote + "/annuaire");
        regler("Serveur", "ws://" + hote + "/{0}");
        Installee("200", "4");
        Script(REPOND);
        s = Lancer(12, out erreur);
        Cas("Steam joint directement, déjà à jour : SteamCMD n'est pas lancé", s >= 0 && erreur == null && !SteamCmdLance(), Vu(s, erreur));
        satures = 1;
        s = Lancer(12, out erreur);
        Cas("premier serveur de Steam saturé : le suivant répond", s >= 0 && erreur == null && !SteamCmdLance(), Vu(s, erreur));
        Installee("100", "4");
        s = Lancer(12, out erreur);
        Cas("Steam joint directement, nouvelle version : elle s'installe", s >= 0 && erreur == null && MiseAJourDemandee(), Vu(s, erreur));
        foreach (string p in new[] { "coupe la ligne", "ne dit rien", "répond n'importe quoi", "refuse la connexion", "ne connaît pas le jeu", "change de forme" })
        {
            panne = p;
            if (p == "ne dit rien") regler("Delai", 700);
            Installee("100", "4");
            Script(REPOND);
            s = Lancer(12, out erreur);
            bool installe = s >= 0 && erreur == null && MiseAJourDemandee();
            string vu = Vu(s, erreur);
            Installee("200", "4");
            Script(REPOND);
            s = Lancer(12, out erreur);
            Cas("Steam " + p + " : SteamCMD décide", installe && s >= 0 && erreur == null && SteamCmdLance() && !MiseAJourDemandee(), vu + " / " + Vu(s, erreur));
            regler("Delai", 5000);
        }

        // Bannis : deux hôtes, chacun avec les siens d'avant, et un monde qui passe de l'un à l'autre.
        var bannis = type.Assembly.GetType("Cloudex.BannisPalworld");
        string liste = (string)type.GetField("ListeBannis").GetValue(null), monde = Path.Combine(racine, "monde");
        Directory.CreateDirectory(Path.GetDirectoryName(liste));
        Directory.CreateDirectory(monde);
        string verse = null;
        bool deja = false;
        Action<string> autrePc = l => { File.Delete(liste + ".avant-cloudex"); File.WriteAllText(liste, l); verse = Path.Combine(racine, "pc" + Guid.NewGuid().ToString("N"), "verse.txt"); };
        Func<string> poser = () => { bannis.GetMethod("Poser").Invoke(null, new object[] { monde, verse, deja }); return string.Join(" ", File.ReadAllLines(liste)); };
        autrePc("steam_1,A\nsteam_2,B\n");
        poser();
        autrePc("steam_2,B\nsteam_3,C\n");
        string reunis = poser();
        Cas("bannis d'avant : ceux du second hôte s'ajoutent à ceux du premier", reunis == "steam_1 steam_2 steam_3", reunis);
        bannis.GetMethod("Noter").Invoke(null, new object[] { monde, "steam_3", null, null });
        reunis = poser();
        Cas("débanni : la liste d'avant du PC ne le remet pas", reunis == "steam_1 steam_2", reunis);
        // L'appli d'avant réécrit la liste sans dire qui est débanni.
        Action<string> ancienne = id => File.WriteAllText(Path.Combine(monde, "cloudex-bannis.json"), "{\"bannis\":[{\"id\":\"" + id + "\",\"nom\":\"x\"}]}");
        ancienne("steam_1");
        reunis = poser();
        Cas("débanni avec l'appli d'avant : le PC qui a déjà versé sa liste ne le remet pas", reunis == "steam_1", reunis);
        autrePc("steam_1,A\nsteam_2,B\n");
        File.Copy(liste, liste + ".avant-cloudex");
        deja = true;
        reunis = poser();
        deja = false;
        reunis += " / " + poser();
        Cas("monde déjà hébergé ici avant cette règle : sa liste compte comme versée", reunis == "steam_1 / steam_1", reunis);
        autrePc("steam_4,D\n");
        deja = true;
        reunis = poser();
        deja = false;
        Cas("monde hébergé ici avant toute liste par monde : ses bannis s'ajoutent", reunis == "steam_1 steam_4", reunis);

        File.Delete(exe);
        Script("echo \"Error! App '2394010' state is 0x202 after update job.\"");
        s = Lancer(12, out erreur);
        Cas("première installation ratée : l'erreur remonte", s >= 0 && erreur != null && erreur.Contains("0x202"), Vu(s, erreur));

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko > 0 ? 1 : 0;
    }
}
