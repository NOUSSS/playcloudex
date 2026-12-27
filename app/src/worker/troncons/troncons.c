// Le calcul des tronçons d'une région (../regions.js) : zlib d'origine au niveau 6, celui de Java, et la comparaison de
// deux versions d'un tronçon décompressé, comme Regions.Comparer dans l'appli.
#include "zlib.h"

#define EXPORT(nom) __attribute__((export_name(nom)))
typedef unsigned char u8;

static u8 tas[400 * 1024] __attribute__((aligned(16)));   // deflate et inflate en demandent 310 Ko, une fois
static unsigned pris;
static voidpf donner(voidpf o, uInt n, uInt m) {
  void *p = tas + pris;
  pris += (n * m + 15) & ~15u;
  return pris <= sizeof tas ? p : Z_NULL;
}
static void rendre(voidpf o, voidpf p) {}
char *z_errmsg[10];
unsigned long crc32(unsigned long c, const u8 *b, unsigned n) { return 0; }   // pour le gzip seulement

static z_stream s, r;
static void allouer(z_stream *f) { f->zalloc = donner; f->zfree = rendre; }
// Longueur du flux zlib, 0 si « m » octets n'y suffisent pas.
EXPORT("compresser") unsigned compresser(u8 *e, unsigned n, u8 *d, unsigned m) {
  if (!s.state) {
    allouer(&s);
    if (deflateInit(&s, 6) != Z_OK) return 0;
  } else deflateReset(&s);
  s.next_in = e;
  s.avail_in = n;
  s.next_out = d;
  s.avail_out = m;
  return deflate(&s, Z_FINISH) == Z_STREAM_END ? s.total_out : 0;
}

// Longueur décompressée, 0 si le flux est abîmé ou plus long que « m ».
EXPORT("decompresser") unsigned decompresser(u8 *e, unsigned n, u8 *d, unsigned m) {
  if (!r.state) {
    allouer(&r);
    if (inflateInit(&r) != Z_OK) return 0;
  } else inflateReset(&r);
  r.next_in = e;
  r.avail_in = n;
  r.next_out = d;
  r.avail_out = m;
  return inflate(&r, Z_FINISH) == Z_STREAM_END ? r.total_out : 0;
}

enum { BLOC = 16, REPERES = 1 << 14, NEUF = 0, COPIE = 1 };
static int reperes[REPERES];
static u8 *o, *x;
static unsigned long long huit(const u8 *b) { unsigned long long v; __builtin_memcpy(&v, b, 8); return v; }
static unsigned empreinte(const u8 *b) { return (huit(b) * 0x9E3779B97F4A7C15ull ^ huit(b + 8) * 0xC2B2AE3D27D4EB4Full) >> 50; }
static int pareils(const u8 *a, const u8 *b, unsigned n) { while (n && *a == *b) a++, b++, n--; return !n; }
static void nombre(unsigned v) { for (; v >= 128; v >>= 7) *o++ = v | 128; *o++ = v; }
static void prendre(const u8 *b, unsigned n) { if (n) { *o++ = NEUF; nombre(n); __builtin_memcpy(x, b, n); x += n; } }

// Écrit les ordres et les octets nouveaux ; leurs deux longueurs dans « fini ». Un ordre avance de 16 octets au moins :
// les ordres sont plus courts que « neuf » (plus une marge de 16).
EXPORT("comparer") void comparer(const u8 *vieux, unsigned nv, const u8 *neuf, unsigned nn, u8 *ordres, u8 *octets, unsigned *fini) {
  o = ordres;
  x = octets;
  __builtin_memset(reperes, -1, sizeof reperes);
  for (int p = (int)(nv / BLOC * BLOC) - BLOC; p >= 0; p -= BLOC) reperes[empreinte(vieux + p)] = p;
  unsigned i = 0, fait = 0, suite = 0;
  while (i < nn) {
    unsigned p = suite, n = nn - i < BLOC ? nn - i : BLOC;
    if (p + n > nv || !pareils(neuf + i, vieux + p, n)) {
      int q = n < BLOC ? -1 : reperes[empreinte(neuf + i)];
      if (q < 0 || !pareils(neuf + i, vieux + q, BLOC)) { i++; suite++; continue; }
      p = q;
    }
    while (i + n < nn && p + n < nv && neuf[i + n] == vieux[p + n]) n++;
    while (i > fait && p > 0 && neuf[i - 1] == vieux[p - 1]) i--, p--, n++;
    prendre(neuf + fait, i - fait);
    *o++ = COPIE;
    nombre(p);
    nombre(n);
    fait = i += n;
    suite = p + n;
  }
  prendre(neuf + fait, nn - fait);
  fini[0] = o - ordres;
  fini[1] = x - octets;
}
