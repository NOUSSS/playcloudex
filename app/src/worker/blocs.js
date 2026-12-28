// Ce qui a changé dans une région (.mca) entre deux jours. <id>/blocs/<génération>-<morceau>.gz : une ligne de JSON d'en-tête, puis une
// par région. n : chunks vus pour la première fois ; t : [chunk, minutes passées, …] ; p : palette ; b : { "chunk,Y": [blocs sautés,
// combien, rang d'avant, rang d'après, …] } dans l'ordre y, z, x. Se relit dans les deux sens, depuis n'importe quel monde du serveur, sauf région « refaite ».
import { inflateSync, gzipSync } from "node:zlib";

const NOTES_MAX = 1e6;   // nombres dans « b » ; au-delà (région refaite), la mémoire du Worker n'y suffirait pas
const SECTEUR = 4096, TRONCONS = 1024, BLOCS = 4096, CHUNK_MAX = 16 * 1024 * 1024;
// Les propriétés qui font un autre bloc (dalle doublée, escalier retourné). Les autres bougent seules : portes, cultures, redstone, eau.
const POSEES = ["type", "axis", "facing", "half"];
const TAILLES = [0, 1, 2, 4, 8, 4, 8];
const texte = new TextDecoder();

// Lecture directe des octets du NBT : tout déplier en objets prendrait dix fois plus de calcul.
class Nbt {
  constructor(o) { this.o = o; this.d = new DataView(o.buffer, o.byteOffset, o.byteLength); this.p = 0; }
  nom() { const n = this.d.getUint16(this.p), t = texte.decode(this.o.subarray(this.p + 2, this.p + 2 + n)); this.p += 2 + n; return t; }
  sauter(type) {
    if (type >= 1 && type <= 6) this.p += TAILLES[type];
    else if (type === 8) this.p += 2 + this.d.getUint16(this.p);
    else if (type === 7 || type === 11 || type === 12) this.p += 4 + this.combien(0) * (type === 7 ? 1 : type === 11 ? 4 : 8);
    else if (type === 9) this.liste((t) => this.sauter(t));
    else if (type === 10) this.objet((n, t) => this.sauter(t));
    else throw new Error("nbt");
  }
  // Un nombre négatif ou plus grand que le fichier ferait tourner la lecture sans fin.
  combien(ou) { const n = this.d.getInt32(this.p + ou); if (n < 0 || n > this.o.length) throw new Error("nbt"); return n; }
  liste(faire) {
    const t = this.o[this.p], n = this.combien(1);
    this.p += 5;
    for (let i = 0; i < n; i++) faire(t);
  }
  objet(faire) { for (let t; (t = this.o[this.p++]);) faire(this.nom(), t); }
  valeur(type) {
    const p = this.p;
    this.sauter(type);
    if (type === 1) return this.d.getInt8(p);
    if (type === 2) return this.d.getInt16(p);
    if (type === 3) return this.d.getInt32(p);
    if (type === 4) return Number(this.d.getBigInt64(p));
    if (type === 8) return texte.decode(this.o.subarray(p + 2, this.p));
    if (type === 10) { const r = {}; this.p = p; this.objet((n, t) => { r[n] = this.valeur(t); }); return r; }
    return null;
  }
}

// Le chunk d'une case : { minutes, sections: Map Y -> octets de block_states } ; null s'il n'y en a pas d'entier.
function chunk(brut) {
  if (!brut || brut[4] !== 2) return null;
  const n = new Nbt(inflateSync(brut.subarray(5), { maxOutputLength: CHUNK_MAX }));
  let statut = "", temps = 0;
  const sections = new Map();
  n.p = 1; n.nom();
  n.objet((nom, t) => {
    if (nom === "Status" && t === 8) statut = n.valeur(t);
    else if (nom === "InhabitedTime" && t === 4) temps = n.valeur(t);
    else if (nom === "sections" && t === 9) n.liste((t) => {
      if (t !== 10) return n.sauter(t);
      let y = null, etats = null;
      n.objet((nom, t) => { const p = n.p; if (nom === "Y") y = n.valeur(t); else { n.sauter(t); if (nom === "block_states" && t === 10) etats = n.o.subarray(p, n.p); } });
      if (y !== null && etats) sections.set(y, etats);
    });
    else n.sauter(t);
  });
  return /(^|:)full$/.test(statut) ? { temps, sections } : null;
}

const court = (x) => String(x).replace(/^minecraft:/, "");
// Entrée de palette : { Name, Properties } jusqu'à 1.21, { id, properties }, { "": nom } ou le nom seul depuis.
function etat(p) {
  if (typeof p === "string") return { cle: court(p), nom: court(p) };
  const nom = court(p.Name || p.id || p[""] || "air"), props = Object.entries(p.Properties || p.properties || {}).sort(([a], [b]) => (a < b ? -1 : 1));
  const ecrire = (l) => (l.length ? nom + "[" + l.map((x) => x.join("=")).join(",") + "]" : nom);
  return { cle: ecrire(props.filter(([k]) => POSEES.includes(k))), nom: ecrire(props) };
}

const AIR = { palette: [{ cle: "air", nom: "air" }], indice: () => 0 };
// Les blocs d'une section : palette, et l'indice de chacun dans l'ordre du jeu (y, z, x).
function section(octets) {
  if (!octets) return AIR;
  const n = new Nbt(octets), palette = [];
  let longs = null;
  n.objet((nom, t) => {
    if (nom === "palette" && t === 9) n.liste((t) => palette.push(etat(n.valeur(t))));
    else if (nom === "data" && t === 12) { const p = n.p; n.sauter(t); longs = new DataView(octets.buffer, octets.byteOffset + p + 4, n.p - p - 4); }
    else n.sauter(t);
  });
  if (!palette.length) return AIR;
  if (palette.length === 1 || !longs) return { palette, indice: () => 0 };
  const bits = Math.max(4, 32 - Math.clz32(palette.length - 1)), parLong = Math.floor(64 / bits), masque = (1 << bits) - 1;
  if (longs.byteLength < Math.ceil(BLOCS / parLong) * 8) throw new Error("section");
  return { palette, indice(i) {
    const p = Math.floor(i / parLong) * 8, b = (i % parLong) * bits;
    if (b >= 32) return (longs.getUint32(p) >>> (b - 32)) & masque;
    const bas = longs.getUint32(p + 4) >>> b;
    return (b + bits > 32 ? bas | (longs.getUint32(p) << (32 - b)) : bas) & masque;
  } };
}

const pareils = (a, b) => a.length === b.length && !Buffer.compare(a, b);

function caseDe(region, i) {
  if (!region || region.length < 2 * SECTEUR) return null;
  const d = new DataView(region.buffer, region.byteOffset, region.byteLength), debut = (d.getUint32(4 * i) >>> 8) * SECTEUR;
  if (debut < 2 * SECTEUR || debut + 5 > region.length) return null;
  const n = d.getUint32(debut);
  return n < 1 || debut + 4 + n > region.length ? null : region.subarray(debut, debut + 4 + n);
}

// Une ligne de JSON sans le chemin de la région, ou null si rien n'a changé. « avant » : null pour une région neuve.
export function comparerRegions(avant, apres) {
  const p = [], rangs = new Map(), n = [], t = [], b = {};
  let illisibles = 0, notes = 0;
  const rang = (e) => { let r = rangs.get(e.nom); if (r === undefined) { rangs.set(e.nom, r = p.length); p.push(e.nom); } return r; };
  for (let i = 0; i < TRONCONS; i++) {
    const vieux = caseDe(avant, i), neuf = caseDe(apres, i);
    if (!neuf || (vieux && pareils(vieux, neuf))) continue;
    try {
      const c = chunk(neuf), a = c && chunk(vieux);
      if (!c) continue;
      // Un chunk généré d'avance n'a encore vu personne.
      if (c.temps > 0 && !(a && a.temps > 0)) n.push(i);
      const minutes = Math.floor(c.temps / 1200) - Math.floor((a ? a.temps : 0) / 1200);
      if (minutes > 0) t.push(i, minutes);
      if (!a || notes > NOTES_MAX) continue;
      for (const y of new Set([...a.sections.keys(), ...c.sections.keys()])) {
        const sa = a.sections.get(y), sc = c.sections.get(y);
        if (sa && sc && pareils(sa, sc)) continue;
        const x = section(sa), z = section(sc), l = [];
        let suivant = 0;
        for (let k = 0; k < BLOCS; k++) {
          const ex = x.palette[x.indice(k)], ez = z.palette[z.indice(k)];
          if (ex.cle === ez.cle) continue;
          const rx = rang(ex), rz = rang(ez), fin = l.length;
          // Même changement que le bloc juste avant : la suite s'allonge.
          if (fin && k === suivant && l[fin - 2] === rx && l[fin - 1] === rz) l[fin - 3]++;
          else l.push(k - suivant, 1, rx, rz);
          suivant = k + 1;
        }
        if (l.length) b[i + "," + y] = l;
        notes += l.length;
      }
    } catch (e) { illisibles++; }
  }
  if (!n.length && !t.length && !p.length && !illisibles) return null;
  return { ...(n.length ? { n } : {}), ...(t.length ? { t } : {}), ...(notes > NOTES_MAX ? { refaite: 1 } : p.length ? { p, b } : {}), ...(illisibles ? { illisibles } : {}) };
}

export const ligne = (o) => gzipSync(JSON.stringify(o) + "\n", { level: 6 });
