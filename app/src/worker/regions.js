// Une région (.mca) comme différence avec sa version d'avant, tronçons décompressés : même format que Regions.cs de
// l'appli. Le tronçon refait est recompressé comme par Java, avec le zlib d'origine en wasm (troncons/) : celui du Worker,
// plus rapide, ne rend pas les mêmes octets. Qui refait une région en vérifie le sha256.
import { deflateRawSync, inflateRawSync } from "node:zlib";
import tronconsWasm from "./troncons.wasm";

const SECTEUR = 4096, TRONCONS = 1024;
// Décompressés : une différence, un tronçon, tous ceux à refaire d'une région. Mêmes limites dans Regions.cs.
export const DIFFERENCE_OUVERTE = 8 * 1024 * 1024;
const TRONCON_MAX = 1024 * 1024, REGION_OUVERTE = 32 * 1024 * 1024;
const [NEUF, COPIE, REPRIS, REFAIT, REFAIT_DE_RIEN, DONNE] = [0, 1, 2, 3, 4, 5];

// Mémoire du moteur : le tronçon neuf, l'ancien ou le résultat, les ordres, les octets nouveaux.
const PLACE = TRONCON_MAX + (TRONCON_MAX >> 8) + 1024;
let moteur = null;
function lireMoteur() {
  if (moteur) return moteur;
  const e = new WebAssembly.Instance(tronconsWasm).exports, p = e.__heap_base.value;
  e.memory.grow(Math.ceil((p + 4 * PLACE + 8 - e.memory.buffer.byteLength) / 65536));
  return (moteur = { e, m: new Uint8Array(e.memory.buffer), neuf: p, autre: p + PLACE, ordres: p + 2 * PLACE, octets: p + 3 * PLACE, fini: p + 4 * PLACE });
}

// Le tronçon « t » décompressé en « ou », sans rien laisser au ramasse-miettes du Worker (128 Mo) ; sa longueur, 0 si illisible.
function ouvrir(t, ou) {
  const { e, m, ordres } = lireMoteur();
  if (!t || t[4] !== 2 || t.length > PLACE) return 0;
  m.set(t.subarray(5), ordres);
  return e.decompresser(ordres, t.length - 5, ou, TRONCON_MAX);
}

const entier = (b, p) => (b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]) >>> 0;

// Où est le tronçon d'une case, sa longueur en tête comprise ; null : aucun.
function troncon(r, i) {
  if (i >= TRONCONS || r.length < 2 * SECTEUR) return null;
  const debut = (entier(r, 4 * i) >>> 8) * SECTEUR;
  if (debut < 2 * SECTEUR || debut + 5 > r.length) return null;
  const n = entier(r, debut);
  return n < 1 || debut + 4 + n > r.length ? null : r.subarray(debut, debut + 4 + n);
}

// Lève une erreur si la différence ne se lit pas, ou ne remplit pas exactement « taille » octets.
export function appliquer(vieux, difference, taille) {
  const z = inflateRawSync(difference, { maxOutputLength: DIFFERENCE_OUVERTE });
  const d = new DataView(z.buffer, z.byteOffset, z.byteLength), fin = 8 + d.getInt32(4, true);
  if (d.getInt32(0, true) !== taille || fin < 8 || fin > z.length) throw new Error("entete");
  const { e, m, neuf: entree, autre: sortie, octets: avant } = lireMoteur();
  const neuf = new Uint8Array(taille);
  let p = 8, octets = fin, ici = 0, source = null, reste = 0, fait = 0, ouverts = 0;   // reste : ce qui manque au tronçon à refaire
  const nombre = () => {
    let v = 0;
    for (let s = 0; s < 35; s += 7) { const b = z[p++]; v += (b & 127) * 2 ** s; if (b < 128 && p <= fin) return v; }
    throw new Error("nombre");
  };
  const poser = (o) => { neuf.set(o, ici); ici += o.length; };   // trop long : set lève une erreur
  const prendre = (n) => { if (octets + n > z.length) throw new Error("octets"); octets += n; return z.subarray(octets - n, octets); };
  const existant = (i) => { const t = troncon(vieux, i); if (!t) throw new Error("troncon"); return t; };
  const finir = () => {
    const n = e.compresser(entree, fait, sortie + 5, PLACE - 5);
    if (!n) throw new Error("compression");
    new DataView(m.buffer).setUint32(sortie, n + 1);
    m[sortie + 4] = 2;
    poser(m.subarray(sortie, sortie + 5 + n));
    source = null;
  };
  while (p < fin) {
    const ordre = z[p++], a = nombre(), b = ordre === NEUF ? 0 : nombre();
    if (ordre === NEUF || ordre === COPIE) {
      const n = ordre === NEUF ? a : b, de = source || vieux;
      if (ordre === COPIE && a + n > de.length) throw new Error("copie");
      const pris = ordre === NEUF ? prendre(n) : de.subarray(a, a + n);
      if (!source) { poser(pris); continue; }
      if (n > reste) throw new Error("troncon");
      m.set(pris, entree + fait);
      fait += n;
      if (!(reste -= n)) finir();
    } else if (source) throw new Error("ordre");
    else if (ordre === DONNE) poser(prendre(b));
    else if (ordre === REPRIS) poser(existant(a));
    else if (ordre === REFAIT || ordre === REFAIT_DE_RIEN) {
      if (!b || b > TRONCON_MAX || (ouverts += b) > REGION_OUVERTE) throw new Error("taille");
      source = m.subarray(avant, avant + (ordre === REFAIT ? ouvrir(existant(a), avant) : 0));
      reste = b;
      fait = 0;
    } else throw new Error("ordre");
  }
  if (source || ici !== taille || octets !== z.length) throw new Error("incomplet");
  if (z.length > 65536) z.buffer.transfer(0);   // comme liberer (cloudex-serveurs.js)
  return neuf;
}

// null : illisible, ou trop grosse pour valoir la peine. Rien ne dit ici que l'appli recompressera un tronçon à l'identique :
// elle vérifie le sha256 et reprend la région entière sinon.
export function difference(vieux, neuf) {
  if (neuf.length < 2 * SECTEUR) return null;
  const { e, m, neuf: pn, autre: pv, ordres: po, octets: px, fini } = lireMoteur();
  const ordres = [], octets = [];
  let total = 8;
  const nombre = (v) => { const t = []; for (; v >= 128; v = Math.floor(v / 128)) t.push(v % 128 | 128); t.push(v); return t; };
  const ordre = (...o) => { ordres.push(o); total += o.length; };
  const donner = (o) => { octets.push(o); total += o.length; };
  // Hors des tronçons (table, zéros, restes) : pareil au même endroit, ou donné tel quel.
  const hors = (debut, fin) => {
    while (debut < fin) {
      const n = Math.min(fin, (Math.floor(debut / SECTEUR) + 1) * SECTEUR) - debut, o = neuf.subarray(debut, debut + n);
      if (debut + n <= vieux.length && !Buffer.compare(o, vieux.subarray(debut, debut + n))) ordre(COPIE, ...nombre(debut), ...nombre(n));
      else { ordre(NEUF, ...nombre(n)); donner(o); }
      debut += n;
    }
  };
  const troncons = [];
  for (let i = 0; i < TRONCONS; i++) { const t = troncon(neuf, i); if (t) troncons.push([t.byteOffset - neuf.byteOffset, i, t]); }
  troncons.sort((a, b) => a[0] - b[0]);
  let ici = 0, ouverts = 0;
  for (const [debut, i, t] of troncons) {
    if (debut < ici) return null;   // deux tronçons au même endroit
    hors(ici, debut);
    ici = debut + t.length;
    const a = troncon(vieux, i);
    if (a && !Buffer.compare(a, t)) { ordre(REPRIS, ...nombre(i), 0); continue; }
    const avant = ouverts < REGION_OUVERTE ? ouvrir(a, pv) : 0, apres = avant && ouvrir(t, pn);
    ouverts += avant + apres;
    if (apres) {
      e.comparer(pv, avant, pn, apres, po, px, fini);
      const [no, nx] = new Uint32Array(m.buffer, fini, 2);
      if (nx <= 3 * t.length) {
        ordre(REFAIT, ...nombre(i), ...nombre(apres));
        ordres.push(m.slice(po, po + no));
        total += no;
        donner(m.slice(px, px + nx));
        continue;
      }
    }
    ordre(DONNE, ...nombre(i), ...nombre(t.length));
    donner(t);
    if (total > DIFFERENCE_OUVERTE) return null;
  }
  hors(ici, neuf.length);
  if (total > DIFFERENCE_OUVERTE) return null;
  const z = new Uint8Array(total), d = new DataView(z.buffer);
  let p = 8;
  for (const o of ordres) { z.set(o, p); p += o.length; }
  d.setInt32(0, neuf.length, true);
  d.setInt32(4, p - 8, true);
  for (const o of octets) { z.set(o, p); p += o.length; }
  return deflateRawSync(z);
}

// ------------------------------------------------------------------ versions gardées en différences
// Une région d'une ancienne version du monde se garde comme différence avec une plus récente : même clé dans R2 que le fichier
// entier, et { base (sha256), taille } en métadonnées. Une base est entière, ou elle-même une différence.
export const CHAINE_MAX = 8;   // différences à la suite pour refaire une région
export const baseDe = (o) => (o && o.customMetadata && o.customMetadata.base) || null;

// La région que cet objet de R2, déjà demandé, garde comme différence ; null si une de ses bases manque ou si le sha256 n'est
// pas le bon ; une panne de R2 lève une erreur. lireBorne : celui du Worker qui appelle.
export async function refaire(seau, prefixe, h, objet, max, lireBorne) {
  const etapes = [];
  for (let base; (base = baseDe(objet)); objet = await seau.get(prefixe + base)) {
    const taille = Number(objet.customMetadata.taille);
    if (etapes.length >= CHAINE_MAX || !(taille > 0 && taille <= max)) return null;
    etapes.push([await lireBorne(objet.body, DIFFERENCE_OUVERTE), taille]);
  }
  if (!objet) return null;
  const entiere = await lireBorne(objet.body, max);
  try {
    let region = await lireBorne(new Response(entiere).body.pipeThrough(new DecompressionStream("gzip")), max);
    for (const [z, taille] of etapes.reverse()) {
      const neuve = appliquer(region, z, taille);
      region.buffer.transfer(0);   // comme liberer (cloudex-serveurs.js)
      region = neuve;
    }
    return Buffer.from(await crypto.subtle.digest("SHA-256", region)).toString("hex") === h ? region : null;
  } catch (e) {
    return null;
  }
}
