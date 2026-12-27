// Une région (.mca) écrite comme sa différence avec une autre version d'elle-même, pour les sauvegardes de ce
// PC et le trajet avec le cloud (worker/regions.js lit et écrit le même format). Paper réécrit chaque tronçon
// chargé, qui une fois compressé n'a plus rien de commun avec l'ancien : on compare donc les tronçons
// décompressés, et on les recompresse à l'identique en relisant (zlib niveau 6,
// celui de Java). Qui écrit une différence la relit et vérifie son sha256 avant de s'y fier. Si Windows
// change un jour sa compression, la région se relit quand même (« exact » à false), compressée autrement.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Cloudex
{
    static class Regions
    {
        const int Secteur = 4096, Troncons = 1024, Bloc = 16;
        // Neuf et Copie remplissent la région, ou le tronçon en train d'être refait ; les autres portent sur
        // un tronçon entier : repris de l'ancien, refait d'après lui (ou de rien), ou donné tel quel.
        const byte Neuf = 0, Copie = 1, Repris = 2, Refait = 3, RefaitDeRien = 4, Donne = 5;
        const long TronconMax = 64 << 20, RegionMax = 2L << 30;   // décompressés ; au-delà, le tronçon est donné tel quel
        // Sur le trajet, les limites du Worker (regions.js) : une région, puis, décompressés, un tronçon, la différence et
        // tous les tronçons à refaire.
        public const int TailleTrajet = 16 << 20;
        const int TronconTrajet = 1 << 20, DifferenceTrajet = 8 << 20, RefaitsTrajet = 32 << 20;
        static CompressionLevel niveau = CompressionLevel.Optimal;   // le niveau 6 de zlib (changé par l'essai seulement)

        // Le tronçon de chaque case de la région : sa longueur (4 octets), sa compression (1), puis ses
        // octets. Longueur 0 : aucun.
        struct Place { public int Debut, Longueur, Case; }

        static int Entier(byte[] b, int p) { return b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]; }

        static void Poser(byte[] b, int p, int v) { b[p] = (byte)(v >> 24); b[p + 1] = (byte)(v >> 16); b[p + 2] = (byte)(v >> 8); b[p + 3] = (byte)v; }

        static Place[] Places(byte[] r)
        {
            var places = new Place[Troncons];
            if (r.Length < 2 * Secteur) return places;
            for (int i = 0; i < Troncons; i++)
            {
                places[i].Case = i;
                long debut = (long)(Entier(r, 4 * i) >> 8 & 0xFFFFFF) * Secteur;
                if (debut < 2 * Secteur || debut + 5 > r.Length) continue;
                int n = Entier(r, (int)debut);
                if (n < 1 || debut + 4 + n > r.Length) continue;
                places[i].Debut = (int)debut;
                places[i].Longueur = 4 + n;
            }
            return places;
        }

        // La même région sans ce que Minecraft laisse d'anciens tronçons dans ses vides, illisible et mal réduit par gzip : un dixième du
        // cloud. Table douteuse : rendue telle quelle. Pour un monde qu'on copie seulement : ses vides se remplissent en jouant, et
        // nettoyer un monde déjà au cloud le ferait renvoyer et retélécharger en entier.
        public static byte[] SansRestes(byte[] r)
        {
            if (r.Length < 2 * Secteur) return r;
            var propre = new byte[r.Length];
            var pris = new bool[r.Length / Secteur + 1];
            Buffer.BlockCopy(r, 0, propre, 0, 2 * Secteur);
            for (int i = 0; i < Troncons; i++)
            {
                int e = Entier(r, 4 * i), premier = e >> 8 & 0xFFFFFF, nombre = e & 255;
                if (e == 0) continue;
                long debut = (long)premier * Secteur;
                if (premier < 2 || nombre == 0 || debut + 5 > r.Length) return r;
                int n = Entier(r, (int)debut);
                if (n < 1 || n > nombre * Secteur - 4 || debut + 4 + n > r.Length) return r;
                for (int k = premier; k < premier + nombre && k < pris.Length; k++) { if (pris[k]) return r; pris[k] = true; }
                Buffer.BlockCopy(r, (int)debut, propre, (int)debut, 4 + n);
            }
            return propre;
        }

        // Vide : pas en zlib, illisible, ou plus gros que « maxi ».
        static byte[] Decompresser(byte[] r, Place p) { return DecompresserAuPlus(r, p, int.MaxValue); }

        static byte[] DecompresserAuPlus(byte[] r, Place p, long maxi)
        {
            if (p.Longueur < 5 + 8 || r[p.Debut + 4] != 2) return new byte[0];
            try
            {
                using (var source = new DeflateStream(new MemoryStream(r, p.Debut + 7, p.Longueur - 7), CompressionMode.Decompress))
                    return Flux.Lire(source, maxi);
            }
            catch (InvalidDataException) { return new byte[0]; }
        }

        // Le tronçon entier : longueur, compression (2 : zlib), octets.
        static byte[] Compresser(byte[] brut)
        {
            using (var m = new MemoryStream(brut.Length / 4 + 64))
            {
                m.Write(new byte[] { 0, 0, 0, 0, 2, 0x78, 0x9C }, 0, 7);
                using (var z = new DeflateStream(m, niveau, true)) z.Write(brut, 0, brut.Length);
                uint a = 1, b = 0;   // Adler-32
                for (int i = 0; i < brut.Length; )
                {
                    for (int fin = Math.Min(i + 5552, brut.Length); i < fin; i++) { a += brut[i]; b += a; }
                    a %= 65521;
                    b %= 65521;
                }
                foreach (uint v in new[] { b >> 8, b & 255, a >> 8, a & 255 }) m.WriteByte((byte)v);
                byte[] fini = m.ToArray();
                Poser(fini, 0, fini.Length - 4);
                return fini;
            }
        }

        static bool Pareils(byte[] a, int i, byte[] b, int j, int n)
        {
            if (i < 0 || j < 0 || i + n > a.Length || j + n > b.Length) return false;
            for (int k = 0; k < n; k++) if (a[i + k] != b[j + k]) return false;
            return true;
        }

        static int Empreinte(byte[] b, int p)
        {
            unchecked
            {
                ulong x = BitConverter.ToUInt64(b, p) * 0x9E3779B97F4A7C15UL ^ BitConverter.ToUInt64(b, p + 8) * 0xC2B2AE3D27D4EB4FUL;
                return (int)(x >> 40);   // 24 bits
            }
        }

        // Suite d'ordres : copier n octets de l'ancien à partir de p, ou en prendre n nouveaux.
        class Ordres
        {
            readonly MemoryStream ordres = new MemoryStream(), octets = new MemoryStream();
            readonly BinaryWriter o;
            public Ordres() { o = new BinaryWriter(ordres); }
            void Nombre(int v) { uint u = (uint)v; for (; u >= 128; u >>= 7) o.Write((byte)(u | 128)); o.Write((byte)u); }
            public void Prendre(byte[] b, int p, int n) { if (n == 0) return; o.Write(Neuf); Nombre(n); octets.Write(b, p, n); }
            public void Copier(int p, int n) { if (n == 0) return; o.Write(Copie); Nombre(p); Nombre(n); }
            public void Troncon(byte ordre, int cas, int longueur) { o.Write(ordre); Nombre(cas); Nombre(longueur); }
            public long DesOrdres { get { return ordres.Length; } }
            public long DesOctets { get { return octets.Length; } }
            public void Revenir(long nOrdres, long nOctets) { ordres.SetLength(nOrdres); octets.SetLength(nOctets); }
            public void Donner(int cas, byte[] b, int p, int n) { Troncon(Donne, cas, n); octets.Write(b, p, n); }

            public byte[] Fini(int taille)
            {
                using (var m = new MemoryStream())
                {
                    using (var z = new BinaryWriter(new DeflateStream(m, CompressionLevel.Optimal, true)))
                    {
                        z.Write(taille);
                        z.Write((int)ordres.Length);
                        z.Write(ordres.ToArray());
                        z.Write(octets.ToArray());
                    }
                    return m.ToArray();
                }
            }
        }

        // Le contenu décompressé d'un tronçon d'après l'ancien : les blocs de 16 octets de l'ancien sont
        // repérés, puis chaque morceau retrouvé est étendu tant qu'il est pareil.
        static void Comparer(byte[] vieux, byte[] neuf, Ordres o)
        {
            var reperes = new Dictionary<int, int>(vieux.Length / Bloc + 1);
            for (int p = vieux.Length / Bloc * Bloc - Bloc; p >= 0; p -= Bloc) reperes[Empreinte(vieux, p)] = p;
            int i = 0, pris = 0, suite = 0;
            while (i < neuf.Length)
            {
                int p = suite;
                if (!Pareils(neuf, i, vieux, p, Math.Min(Bloc, neuf.Length - i))
                    && (i + Bloc > neuf.Length || !reperes.TryGetValue(Empreinte(neuf, i), out p) || !Pareils(neuf, i, vieux, p, Bloc)))
                {
                    i++;
                    suite++;   // un octet changé sur place : la suite reprend juste après
                    continue;
                }
                int n = 0;
                while (i + n < neuf.Length && p + n < vieux.Length && neuf[i + n] == vieux[p + n]) n++;
                while (i > pris && p > 0 && neuf[i - 1] == vieux[p - 1]) { i--; p--; n++; }
                o.Prendre(neuf, pris, i - pris);
                o.Copier(p, n);
                pris = i += n;
                suite = p + n;
            }
            o.Prendre(neuf, pris, neuf.Length - pris);
        }

        // null : pas une région lisible.
        public static byte[] Difference(byte[] vieux, byte[] neuf) { return Ecrire(vieux, neuf, false); }

        // Pour le Worker : un tronçon neuf ou trop changé part tel quel, il n'a rien à y recompresser. null aussi quand la
        // différence dépasse ce qu'il accepte.
        public static byte[] PourTrajet(byte[] vieux, byte[] neuf)
        {
            return Math.Max(vieux.Length, neuf.Length) > TailleTrajet ? null : Ecrire(vieux, neuf, true);
        }

        static byte[] Ecrire(byte[] vieux, byte[] neuf, bool trajet)
        {
            if (vieux.Length < 2 * Secteur || neuf.Length < 2 * Secteur) return null;
            var avant = Places(vieux);
            var apres = Array.FindAll(Places(neuf), x => x.Longueur > 0);
            Array.Sort(apres, (x, y) => x.Debut.CompareTo(y.Debut));
            var o = new Ordres();
            long reste = trajet ? RefaitsTrajet : RegionMax, maxi = trajet ? TronconTrajet : TronconMax;
            int ici = 0;
            foreach (var t in apres)
            {
                if (t.Debut < ici) return null;   // deux tronçons au même endroit
                Reste(vieux, neuf, ici, t.Debut, o);
                ici = t.Debut + t.Longueur;
                var a = avant[t.Case];
                if (a.Longueur == t.Longueur && Pareils(neuf, t.Debut, vieux, a.Debut, t.Longueur)) { o.Troncon(Repris, t.Case, 0); continue; }
                byte[] ancien = trajet ? DecompresserAuPlus(vieux, a, maxi) : null;
                if (trajet && ancien.Length == 0) { o.Donner(t.Case, neuf, t.Debut, t.Longueur); continue; }
                byte[] brut = DecompresserAuPlus(neuf, t, Math.Min(maxi, reste)), refait = Compresser(brut);
                reste -= brut.Length;
                if (brut.Length == 0 || refait.Length != t.Longueur || !Pareils(refait, 0, neuf, t.Debut, t.Longueur)) { o.Donner(t.Case, neuf, t.Debut, t.Longueur); continue; }
                if (!trajet) ancien = DecompresserAuPlus(vieux, a, maxi);
                long nOrdres = o.DesOrdres, nOctets = o.DesOctets;
                o.Troncon(ancien.Length > 0 ? Refait : RefaitDeRien, t.Case, brut.Length);
                Comparer(ancien, brut, o);
                if (!trajet || o.DesOctets - nOctets <= 3L * t.Longueur) continue;
                o.Revenir(nOrdres, nOctets);
                o.Donner(t.Case, neuf, t.Debut, t.Longueur);
            }
            Reste(vieux, neuf, ici, neuf.Length, o);
            if (trajet && 8 + o.DesOrdres + o.DesOctets > DifferenceTrajet) return null;
            return o.Fini(neuf.Length);
        }

        // Hors des tronçons (table, zéros, restes d'anciens tronçons) : pareil au même endroit, ou repris tel quel.
        static void Reste(byte[] vieux, byte[] neuf, int debut, int fin, Ordres o)
        {
            while (debut < fin)
            {
                int n = Math.Min(fin, (debut / Secteur + 1) * Secteur) - debut;
                if (Pareils(neuf, debut, vieux, debut, n)) o.Copier(debut, n);
                else o.Prendre(neuf, debut, n);
                debut += n;
            }
        }

        // « exact » : la région d'origine, à l'octet près tant que la compression de Windows n'a pas changé (à
        // vérifier). Sinon : les mêmes tronçons et leurs dates, rangés à neuf ; « vieux » peut l'être aussi.
        public static byte[] Appliquer(byte[] vieux, byte[] difference, bool exact)
        {
            using (var z = new BinaryReader(new DeflateStream(new MemoryStream(difference), CompressionMode.Decompress)))
            {
                var neuf = new byte[z.ReadInt32()];
                var ordres = new BinaryReader(new MemoryStream(z.ReadBytes(z.ReadInt32())));
                var avant = Places(vieux);
                var troncons = new byte[Troncons][];
                int ici = 0, fait = 0, cas = 0;
                byte[] source = null, brut = null;   // le tronçon en train d'être refait
                while (ordres.BaseStream.Position < ordres.BaseStream.Length)
                {
                    byte ordre = ordres.ReadByte();
                    int a = Nombre(ordres), b = ordre == Neuf ? 0 : Nombre(ordres);
                    byte[] entier;
                    if (ordre == Refait || ordre == RefaitDeRien)
                    {
                        source = ordre == Refait ? Decompresser(vieux, avant[a]) : new byte[0];
                        brut = new byte[b];
                        cas = a;
                        fait = 0;
                        continue;
                    }
                    if (ordre == Neuf || ordre == Copie)
                    {
                        int n = ordre == Neuf ? a : b;
                        byte[] pris = ordre == Neuf ? z.ReadBytes(n) : brut != null ? source : vieux;
                        int p = ordre == Neuf ? 0 : a;
                        if (brut == null)
                        {
                            // Hors des tronçons, une région rangée à neuf ne garde que les dates.
                            if (exact || ici < 2 * Secteur) Buffer.BlockCopy(pris, p, neuf, ici, n);
                            ici += n;
                            continue;
                        }
                        Buffer.BlockCopy(pris, p, brut, fait, n);
                        fait += n;
                        if (fait < brut.Length) continue;
                        entier = Compresser(brut);
                        brut = null;
                    }
                    else if (ordre == Donne) { cas = a; entier = z.ReadBytes(b); }
                    else
                    {
                        cas = a;
                        entier = new byte[avant[a].Longueur];
                        Buffer.BlockCopy(vieux, avant[a].Debut, entier, 0, entier.Length);
                    }
                    if (exact) Buffer.BlockCopy(entier, 0, neuf, ici, entier.Length);
                    else troncons[cas] = entier;
                    ici += entier.Length;
                }
                return exact ? neuf : Ranger(neuf, troncons);
            }
        }

        static byte[] Ranger(byte[] entete, byte[][] troncons)
        {
            int secteurs = 2;
            foreach (var t in troncons) if (t != null) secteurs += (t.Length + Secteur - 1) / Secteur;
            var r = new byte[secteurs * Secteur];
            Buffer.BlockCopy(entete, Secteur, r, Secteur, Secteur);
            secteurs = 2;
            for (int i = 0; i < Troncons; i++)
            {
                if (troncons[i] == null) continue;
                int n = (troncons[i].Length + Secteur - 1) / Secteur;
                Poser(r, 4 * i, secteurs << 8 | n);
                Buffer.BlockCopy(troncons[i], 0, r, secteurs * Secteur, troncons[i].Length);
                secteurs += n;
            }
            return r;
        }

        static int Nombre(BinaryReader r)
        {
            uint v = 0;
            for (int d = 0; ; d += 7) { byte b = r.ReadByte(); v |= (uint)(b & 127) << d; if (b < 128) return (int)v; }
        }
    }
}
