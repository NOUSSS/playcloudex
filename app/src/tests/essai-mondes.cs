// Essai de MondesSolo (Mondes.cs) : reconnaître une survie Minecraft, refuser ce qui casserait, la
// copier sans y toucher. Mondes fabriqués ici (level.dat et un tronçon) ; un vrai monde en plus si donné.
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-mondes.exe essai-mondes.cs && mono /tmp/build/essai-mondes.exe <Cloudex.exe> [monde]
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

class EssaiMondes : EssaiCommun
{
    static Type type;

    static object Appel(string nom, params object[] a)
    {
        try { return type.GetMethod(nom, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, a.Select(x => x.GetType()).ToArray(), null).Invoke(null, a); }
        catch (TargetInvocationException ex) { return ex.InnerException; }
    }

    // NBT : gros-boutiste, nom puis valeur.
    static byte[] Etiquette(byte t, string nom, byte[] valeur)
    {
        return new[] { t }.Concat(Chaine(nom)).Concat(valeur).ToArray();
    }
    static byte[] Chaine(string s) { var o = Encoding.UTF8.GetBytes(s); return new[] { (byte)(o.Length >> 8), (byte)o.Length }.Concat(o).ToArray(); }
    static byte[] Gros(long v, int n) { return Enumerable.Range(0, n).Select(i => (byte)(v >> (8 * (n - 1 - i)))).ToArray(); }
    static byte[] Bloc(params byte[][] e) { return e.SelectMany(x => x).Concat(new byte[1]).ToArray(); }

    static void Monde(string dossier, string version, string marque, string bloc)
    {
        Directory.CreateDirectory(Path.Combine(dossier, "region"));
        var data = Bloc(Etiquette(8, "LevelName", Chaine("Ma §6survie")), Etiquette(3, "GameType", Gros(1, 4)), Etiquette(1, "Difficulty", Gros(3, 1)),
            Etiquette(11, "saute", Gros(2, 4).Concat(new byte[8]).ToArray()), Etiquette(4, "LastPlayed", Gros(1700000000000, 8)),
            Etiquette(9, "ServerBrands", new byte[] { 8 }.Concat(Gros(1, 4)).Concat(Chaine(marque)).ToArray()),
            Etiquette(10, "WorldGenSettings", Bloc(Etiquette(4, "seed", Gros(-42, 8)))),
            Etiquette(10, "Version", Bloc(Etiquette(8, "Name", Chaine(version)))));
        using (var z = new GZipStream(File.Create(Path.Combine(dossier, "level.dat")), CompressionMode.Compress))
        {
            var o = Etiquette(10, "", Bloc(Etiquette(10, "Data", data)));
            z.Write(o, 0, o.Length);
        }
        // Un tronçon (zlib) au secteur 2, avec un seul bloc dans sa palette.
        var m = new MemoryStream();
        m.Write(new byte[] { 0x78, 0x9c }, 0, 2);
        using (var z = new DeflateStream(m, CompressionMode.Compress, true))
        {
            var o = Etiquette(10, "", Bloc(Etiquette(8, "Name", Chaine("minecraft:stone")), Etiquette(8, "Name", Chaine(bloc))));
            z.Write(o, 0, o.Length);
        }
        var region = new byte[12288];
        region[2] = 2; region[3] = 1;
        Gros(m.Length + 1, 4).CopyTo(region, 8192);
        region[8196] = 2;
        m.ToArray().CopyTo(region, 8197);
        File.WriteAllBytes(Path.Combine(dossier, "region", "r.0.0.mca"), region);
        File.WriteAllText(Path.Combine(dossier, "session.lock"), "x");
    }

    static string Texte(object d, string cle) { var v = ((Dictionary<string, object>)d)[cle]; return v == null ? null : v.ToString(); }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var exe = Assembly.LoadFrom(args[0]);
        type = exe.GetType("Cloudex.MondesSolo");
        string base_ = Path.Combine(Path.GetTempPath(), "essai-mondes-" + Guid.NewGuid().ToString("N"));
        try
        {
            string a = Path.Combine(base_, "Survie"), b = Path.Combine(base_, "Creer"), c = Path.Combine(base_, "Sodium"), e = Path.Combine(base_, "Essai");
            Monde(a, "1.21.11", "vanilla", "minecraft:dirt");
            Monde(b, "1.21.1", "fabric", "create:cogwheel");
            Monde(c, "1.21.1", "fabric", "minecraft:dirt");
            Monde(e, "26w03a", "vanilla", "minecraft:dirt");
            var d = Appel("Decrire", a);
            Cas("monde du jeu : nom sans couleurs, version, date, rien ne l'empêche", Texte(d, "nom") == "Ma survie" && Texte(d, "version") == "1.21.11" && Texte(d, "date") == "1700000000000" && Texte(d, "refus") == null);
            Cas("empreinte de 32 caractères, la même à chaque lecture", Texte(d, "origine").Length == 32 && Texte(d, "origine") == Texte(Appel("Decrire", a), "origine"));
            Cas("un autre monde de même graine a une autre empreinte", Texte(d, "origine") != Texte(Appel("Decrire", c), "origine"));
            Cas("blocs de mods : refusé", (Texte(Appel("Decrire", b), "refus") ?? "").StartsWith("Mods Fabric"));
            Cas("Fabric sans bloc de mod (Sodium…) : accepté", Texte(Appel("Decrire", c), "refus") == null && Appel("Verifier", c, "1.21.1", CancellationToken.None) is Dictionary<string, object>);
            Cas("version d'essai : refusée", (Texte(Appel("Decrire", e), "refus") ?? "").StartsWith("Version d'essai"));
            Cas("serveur plus ancien que le monde : refusé", Appel("Verifier", a, "1.21.10", CancellationToken.None) is Exception);
            Cas("serveur plus récent : accepté", Appel("Verifier", a, "26.3", CancellationToken.None) is Dictionary<string, object>);
            using (new FileStream(Path.Combine(a, "session.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                Cas("ouvert dans Minecraft : refusé", (Appel("Verifier", a, "26.3", CancellationToken.None) as Exception ?? new Exception("")).Message.Contains("ouvert dans Minecraft"));
            Cas("dossier quelconque : pas un monde", Appel("Decrire", base_) == null);
            var reglages = Activator.CreateInstance(exe.GetType("Cloudex.ReglagesServeur"));
            Appel("Regler", a, reglages);
            Func<string, object> champ = n => reglages.GetType().GetField(n).GetValue(reglages);
            Cas("mode et difficulté du monde", (string)champ("Mode") == "creative" && (string)champ("Difficulte") == "hard" && !(bool)champ("Hardcore"));

            Directory.CreateDirectory(a + "_nether");
            File.Copy(Path.Combine(a, "level.dat"), Path.Combine(a + "_nether", "level.dat"));
            string telecharge = Path.Combine(base_, "telecharge");
            Directory.CreateDirectory(telecharge);
            System.Diagnostics.Process.Start("ln", "-s '" + a + "' '" + Path.Combine(telecharge, "world") + "'").WaitForExit();
            Cas("dossier world qui est un lien vers un autre monde : refusé", (Texte(Appel("Decrire", telecharge), "refus") ?? "").StartsWith("« world » est un lien"));
            string s = Path.Combine(base_, "serveur");
            var avant = Directory.GetFiles(a, "*", SearchOption.AllDirectories).Select(f => f + File.GetLastWriteTimeUtc(f).Ticks + Convert.ToBase64String(File.ReadAllBytes(f))).ToArray();
            Action<long, long> rien = (x, y) => { };
            var erreur = Appel("Copier", a, s, rien, CancellationToken.None);
            Cas("copie : le monde dans world, son Nether à côté, sans le verrou", erreur == null && File.ReadAllBytes(Path.Combine(s, "world", "region", "r.0.0.mca")).SequenceEqual(File.ReadAllBytes(Path.Combine(a, "region", "r.0.0.mca")))
                && File.Exists(Path.Combine(s, "world_nether", "level.dat")) && !File.Exists(Path.Combine(s, "world", "session.lock")));
            // Deux tronçons, des restes derrière le premier et dans un secteur libre.
            var sale = new byte[5 * 4096];
            for (int i = 8192; i < sale.Length; i++) sale[i] = 7;
            Action<int, int, int> troncon = (i, secteur, octets) => { sale[4 * i + 2] = (byte)secteur; sale[4 * i + 3] = 1; sale[4096 * secteur] = sale[4096 * secteur + 1] = 0; sale[4096 * secteur + 2] = (byte)(octets >> 8); sale[4096 * secteur + 3] = (byte)octets; };
            troncon(0, 2, 1000); troncon(5, 4, 4092);
            var propre = (byte[])sale.Clone();
            Array.Clear(propre, 8192 + 1004, 2 * 4096 - 1004);
            string region = Path.Combine(a, "region", "r.7.7.mca"), copiee = Path.Combine(s + "4", "world", "region", "r.7.7.mca");
            Func<byte[], byte[]> copier = octets => { File.WriteAllBytes(region, octets); Appel("Copier", a, s + "4", rien, CancellationToken.None); var lue = File.ReadAllBytes(copiee); Directory.Delete(s + "4", true); File.Delete(region); return lue; };
            Cas("copie : une région sans ses restes d'anciens tronçons", copier(sale).SequenceEqual(propre));
            sale[4 * 5 + 2] = 2;
            Cas("copie : deux tronçons au même endroit, région laissée telle quelle", copier(sale).SequenceEqual(sale));
            Cas("l'original n'a pas changé", avant.SequenceEqual(Directory.GetFiles(a, "*", SearchOption.AllDirectories).Select(f => f + File.GetLastWriteTimeUtc(f).Ticks + Convert.ToBase64String(File.ReadAllBytes(f)))));
            Action<long, long> rejoue = (x, y) => File.SetLastWriteTimeUtc(Path.Combine(a, "region", "r.0.0.mca"), DateTime.UtcNow);
            Cas("monde réécrit pendant la copie, même taille : refusé", (Appel("Copier", a, s + "2", rejoue, CancellationToken.None) as Exception ?? new Exception("")).Message.Contains("a changé"));
            using (new FileStream(Path.Combine(a, "session.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                Cas("rouvert avant la copie : refusé", (Appel("Copier", a, s + "3", rien, CancellationToken.None) as Exception ?? new Exception("")).Message.Contains("ouvert dans Minecraft"));
        }
        finally { Directory.Delete(base_, true); }
        foreach (var vrai in args.Skip(1))
        {
            var d = Appel("Decrire", vrai);
            var bloc = Appel("BlocDeMod", vrai, 0, CancellationToken.None);
            Cas("vrai monde " + vrai + " : " + Texte(d, "version") + ", " + Texte(d, "taille") + " octets, " + Texte(d, "origine"), Texte(d, "refus") == null && Texte(d, "origine") != null && bloc == null);
        }
        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
