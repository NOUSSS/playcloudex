// Essai de Palworld.SavComplet (Palworld.cs) sur l'exe compilé par mcs : un .sav est-il entier ?
// PlM et PlZ de sorte 0x31 (longueur du fichier = taille compressée + 12) et PlZ de sorte 0x32
// (anciennes versions du jeu : zlib deux fois, la « taille compressée » est celle d'après la
// première décompression). Les fichiers sont fabriqués dans un dossier temporaire, effacé à la fin.
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-sav.exe essai-sav.cs && mono /tmp/build/essai-sav.exe <Cloudex.exe>
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

static class EssaiSav
{
    static int ok, ko;

    static void Cas(string nom, bool bon)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom);
        if (bon) ok++; else ko++;
    }

    // zlib : 2 octets d'en-tête, le flux deflate, puis l'Adler-32 du contenu (gros-boutiste).
    static byte[] Zlib(byte[] contenu)
    {
        using (var m = new MemoryStream())
        {
            m.WriteByte(0x78);
            m.WriteByte(0x9C);
            using (var z = new DeflateStream(m, CompressionMode.Compress, true)) z.Write(contenu, 0, contenu.Length);
            uint a = 1, b = 0;
            foreach (byte x in contenu) { a = (a + x) % 65521; b = (b + a) % 65521; }
            uint adler = (b << 16) | a;
            m.WriteByte((byte)(adler >> 24));
            m.WriteByte((byte)(adler >> 16));
            m.WriteByte((byte)(adler >> 8));
            m.WriteByte((byte)adler);
            return m.ToArray();
        }
    }

    // Un .sav : taille ouverte, taille « compressée », magie, sorte, données.
    static byte[] Sav(uint ouverte, uint compressee, string magie, byte sorte, byte[] donnees)
    {
        using (var m = new MemoryStream())
        {
            m.Write(BitConverter.GetBytes(ouverte), 0, 4);
            m.Write(BitConverter.GetBytes(compressee), 0, 4);
            m.Write(Encoding.ASCII.GetBytes(magie), 0, 3);
            m.WriteByte(sorte);
            m.Write(donnees, 0, donnees.Length);
            return m.ToArray();
        }
    }

    static byte[] Ampute(byte[] t, int n)
    {
        var r = new byte[t.Length - n];
        Array.Copy(t, r, r.Length);
        return r;
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var complet = Assembly.LoadFrom(args[0]).GetType("SurvieGifi.Palworld").GetMethod("SavComplet");
        if (complet == null)
        {
            Console.WriteLine("ECHEC Palworld n'a pas SavComplet");
            return 1;
        }
        string dossier = Path.Combine(Path.GetTempPath(), "essai-sav-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossier);
        try
        {
            int numero = 0;
            Func<byte[], bool> entier = octets =>
            {
                string chemin = Path.Combine(dossier, (++numero) + ".sav");
                File.WriteAllBytes(chemin, octets);
                return (bool)complet.Invoke(null, new object[] { chemin });
            };

            // 400 Ko d'octets variés : une moitié au hasard (toujours la même), une moitié qui se répète.
            var contenu = new byte[400 * 1024];
            var hasard = new Random(34);
            hasard.NextBytes(contenu);
            for (int i = contenu.Length / 2; i < contenu.Length; i++) contenu[i] = (byte)("Level.sav de Palworld "[i % 22] + (i >> 12));

            var plm = Sav((uint)contenu.Length, 100000, "PlM", 0x31, Ampute(contenu, contenu.Length - 100000));
            Cas("PlM 0x31, longueur exacte : entier", entier(plm));
            Cas("PlM 0x31, amputé de 100 octets : incomplet", !entier(Ampute(plm, 100)));

            var une = Zlib(contenu);
            var plz = Sav((uint)contenu.Length, (uint)une.Length, "PlZ", 0x31, une);
            Cas("PlZ 0x31, longueur exacte : entier", entier(plz));
            Cas("PlZ 0x31, amputé de 100 octets : incomplet", !entier(Ampute(plz, 100)));

            // Sorte 0x32 : zlib deux fois, et la « taille compressée » est celle d'après la première décompression.
            var deux = Zlib(une);
            var ancien = Sav((uint)contenu.Length, (uint)une.Length, "PlZ", 0x32, deux);
            Cas("PlZ 0x32 (zlib deux fois) : entier", entier(ancien));
            Cas("PlZ 0x32, amputé de 1000 octets : incomplet", !entier(Ampute(ancien, 1000)));
            Cas("PlZ 0x32, amputé de ses 4 derniers octets : incomplet", !entier(Ampute(ancien, 4)));

            var cnk = new byte[12 + ancien.Length];
            cnk[8] = (byte)'C'; cnk[9] = (byte)'N'; cnk[10] = (byte)'K';
            Array.Copy(ancien, 0, cnk, 12, ancien.Length);
            Cas("PlZ 0x32 derrière 12 octets « CNK » : entier", entier(cnk));

            var quelconques = new byte[700];
            hasard.NextBytes(quelconques);
            Cas("en-tête PlZ 0x32 suivi d'octets quelconques : incomplet", !entier(Sav(1000, 500, "PlZ", 0x32, quelconques)));
            Cas("fichier de 5 octets : incomplet", !entier(new byte[5]));
        }
        finally
        {
            try { Directory.Delete(dossier, true); }
            catch { }
        }

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
