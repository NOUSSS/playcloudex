// Lecture des mondes pour le MCP : fichiers d'une génération, NBT, régions .mca, objets et heures.
// cloudex-serveurs.js a ses propres lecteurs, réduits à ce que montre le site ; ceux-ci gardent tout.
import { inflateSync } from "node:zlib";
import { baseDe, refaire } from "./regions.js";

// ------------------------------------------------------------------ heures

// Heure de Paris lisible (« 2026-12-21 17:05:12 ») : les potes et l'admin vivent à cette heure.
const FORMAT_HEURE = new Intl.DateTimeFormat("fr-FR", {
  timeZone: "Europe/Paris", year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", second: "2-digit", hour12: false,
});
export function heure(ms) {
  if (!Number.isFinite(ms) || ms <= 0) return null;
  const p = Object.fromEntries(FORMAT_HEURE.formatToParts(new Date(ms)).map((x) => [x.type, x.value]));
  return p.year + "-" + p.month + "-" + p.day + " " + (p.hour === "24" ? "00" : p.hour) + ":" + p.minute + ":" + p.second;
}
// « il y a 3 min », « il y a 2 h 05 », « il y a 4 j »
export function ilYa(ms, maintenant = Date.now()) {
  if (!Number.isFinite(ms) || ms <= 0) return null;
  const s = Math.max(0, Math.round((maintenant - ms) / 1000));
  if (s < 90) return "il y a " + s + " s";
  const m = Math.round(s / 60);
  if (m < 90) return "il y a " + m + " min";
  const h = Math.floor(m / 60);
  if (h < 48) return "il y a " + h + " h " + String(m % 60).padStart(2, "0");
  return "il y a " + Math.round(h / 24) + " j";
}
export const duree = (secondes) => {
  if (!Number.isFinite(secondes)) return null;
  const m = Math.round(secondes / 60), h = Math.floor(m / 60);
  return h ? h + " h " + String(m % 60).padStart(2, "0") : m + " min";
};

// ------------------------------------------------------------------ fichiers de R2

// Un fichier du monde : gzippé dans R2 sous son sha256 (<id>/objets/<h>). Décompressé, plus de « max » octets sont
// refusés : les plus grosses régions en font 20 Mo, un fichier NBT ou un chunk quelques-uns.
export const TEXTE_MAX = 16 * 1024 * 1024;
const OBJET_MAX = 48 * 1024 * 1024, NBT_MAX = 16 * 1024 * 1024, JSON_MAX = 8 * 1024 * 1024;
const NBT_VALEURS = 1e6;   // valeurs lues dans un fichier NBT
// Tout un flux, ou null s'il dépasse max octets (lu par morceaux, jamais en entier).
export async function lireBorne(flux, max) {
  const lecteur = flux.getReader(), morceaux = [];
  let n = 0;
  for (;;) {
    const { done, value } = await lecteur.read();
    if (done) break;
    n += value.length;
    if (n > max) { lecteur.cancel().catch(() => {}); return null; }
    morceaux.push(value);
  }
  const tout = new Uint8Array(n);
  let i = 0;
  for (const m of morceaux) { tout.set(m, i); i += m.length; }
  return tout;
}
async function decompresser(flux, max) {
  const o = await lireBorne(flux.pipeThrough(new DecompressionStream("gzip")), max);
  if (!o) throw new Error("fichier trop gros : plus de " + max / 1048576 + " Mo");
  return o;
}
export async function octetsObjet(env, id, h, max = OBJET_MAX) {
  if (!/^[0-9a-f]{64}$/.test(h || "")) return null;
  const o = await env.SEAU.get(id + "/objets/" + h);
  if (!o) return null;
  return baseDe(o) ? refaire(env.SEAU, id + "/objets/", h, o, max, lireBorne) : decompresser(o.body, max);
}

export const gunzip = (octets, max = NBT_MAX) => decompresser(new Response(octets).body, max);
const estGzip = (o) => o && o.length > 2 && o[0] === 0x1f && o[1] === 0x8b;

// Quelques fichiers gardés par instance : une conversation relit souvent la même région.
const MEMOIRE_MAX = 48 * 1024 * 1024;
const enMemoire = new Map();   // id/h -> octets
let octetsEnMemoire = 0;
export async function octetsGardes(env, id, h) {
  const cle = id + "/" + h;
  const deja = enMemoire.get(cle);
  if (deja) { enMemoire.delete(cle); enMemoire.set(cle, deja); return deja; }
  const o = await octetsObjet(env, id, h);
  if (!o) return null;
  if (o.length < MEMOIRE_MAX / 3) {
    enMemoire.set(cle, o);
    octetsEnMemoire += o.length;
    while (octetsEnMemoire > MEMOIRE_MAX && enMemoire.size > 1) {
      const [k, v] = enMemoire.entries().next().value;
      enMemoire.delete(k);
      octetsEnMemoire -= v.length;
    }
  }
  return o;
}

export async function jsonObjet(env, id, h) {
  try { const o = await octetsObjet(env, id, h, JSON_MAX); return o ? JSON.parse(new TextDecoder().decode(o)) : null; } catch (e) { return null; }
}

// Manifeste d'une génération : { generation, date, par, base, fichiers: { chemin: { h, t } } }.
const manifestes = new Map();   // <id>/<generation> -> { m, t (octets) }
const MANIFESTE_MAX = 20 * 1024 * 1024;   // comme cloudex-serveurs.js
export async function manifeste(env, id, generation) {
  const cle = id + "/" + generation;
  if (manifestes.has(cle)) return manifestes.get(cle).m;
  const o = await env.SEAU.get(id + "/mondes/" + generation + ".json");
  if (!o) return null;
  if (o.size > MANIFESTE_MAX) throw new Error("manifeste trop gros");
  const m = await o.json();
  if (!m.date && o.uploaded) m.date = o.uploaded.getTime();
  m.fichiers = m.fichiers || {};
  manifestes.set(cle, { m, t: o.size || 0 });
  while (manifestes.size > 6 || (manifestes.size > 1 && [...manifestes.values()].reduce((n, x) => n + x.t, 0) > MANIFESTE_MAX)) manifestes.delete(manifestes.keys().next().value);
  return m;
}

// Le dossier du monde (« world » d'ordinaire) : celui qui a level.dat.
export function dossierMonde(fichiers) {
  if (fichiers["world/level.dat"]) return "world";
  const c = Object.keys(fichiers).find((x) => /^[^/]+\/level\.dat$/.test(x));
  return c ? c.split("/")[0] : null;
}

// ------------------------------------------------------------------ NBT

// Tableau de longs gardé tel quel (octets grand-boutistes) : états des blocs, carte des hauteurs.
export class Longs {
  constructor(octets) { this.octets = octets; this.length = octets.length / 8; }
  toJSON() { return "[" + this.length + " longs]"; }
}
const DECODEUR = new TextDecoder();
// Lecteur NBT complet : objets sans prototype (une clé « __proto__ » reste une clé), longs en texte au-delà
// de 2^53, tableaux de longs en Longs. « EnderItems » n'est jamais rendu : le coffre de l'Ender est privé,
// comme sur le site.
export function lireNbt(octets, valeursMax = NBT_VALEURS) {
  const d = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  let i = 0, valeurs = 0;
  // Longueur d'un tableau : négative, ou plus longue que le fichier, elle est refusée.
  const longueur = (octet) => { const n = d.getInt32(i); i += 4; if (n < 0 || n * octet > octets.length - i) throw new Error("nbt : longueur " + n); return n; };
  const chaine = () => { const n = d.getUint16(i); i += 2; const t = DECODEUR.decode(octets.subarray(i, i + n)); i += n; return t; };
  const valeur = (type, profondeur) => {
    if (profondeur > 512) throw new Error("nbt trop profond");
    if (++valeurs > valeursMax) throw new Error("nbt trop gros");
    switch (type) {
      case 1: return d.getInt8(i++);
      case 2: i += 2; return d.getInt16(i - 2);
      case 3: i += 4; return d.getInt32(i - 4);
      case 4: { i += 8; const b = d.getBigInt64(i - 8); return b >= -9007199254740991n && b <= 9007199254740991n ? Number(b) : String(b); }
      case 5: i += 4; return d.getFloat32(i - 4);
      case 6: i += 8; return d.getFloat64(i - 8);
      case 7: { const n = longueur(1); const r = octets.subarray(i, i + n); i += n; return r; }
      case 8: return chaine();
      case 9: { const t = d.getInt8(i++); const n = d.getInt32(i); i += 4; const l = []; for (let k = 0; k < n; k++) l.push(valeur(t, profondeur + 1)); return l; }
      case 10: {
        const o = Object.create(null);
        for (;;) {
          const t = d.getInt8(i++);
          if (t === 0) return o;
          const nom = chaine();
          const v = valeur(t, profondeur + 1);
          if (nom !== "EnderItems") o[nom] = v;
        }
      }
      case 11: { const n = longueur(4); const l = new Array(n); for (let k = 0; k < n; k++) { l[k] = d.getInt32(i); i += 4; } return l; }
      case 12: { const n = longueur(8); const r = new Longs(octets.subarray(i, i + 8 * n)); i += 8 * n; return r; }
      default: throw new Error("nbt : type " + type);
    }
  };
  const t = d.getInt8(i++);
  if (t === 0) return null;
  chaine();
  return valeur(t, 0);
}

// Un fichier NBT (.dat) : gzippé d'ordinaire (dans le gzip de R2), parfois brut.
export async function nbtFichier(octets, max = NBT_MAX, valeursMax = NBT_VALEURS) {
  return lireNbt(estGzip(octets) ? await gunzip(octets, max) : octets, valeursMax);
}

// NBT → JSON lisible et borné : tableaux longs résumés, profondeur et longueur limitées.
export function nbtEnJson(v, profondeur = 0, max = { reste: 20000 }) {
  if (--max.reste < 0) return "…";
  if (v == null || typeof v !== "object") return v;
  if (v instanceof Longs) return v.toJSON();
  if (v instanceof Uint8Array) return v.length <= 16 ? [...v] : "[" + v.length + " octets]";
  if (profondeur > 14) return "…";
  if (Array.isArray(v)) {
    if (v.length > 16 && v.every((x) => typeof x === "number")) return v.length > 64 ? "[" + v.length + " nombres]" : v;
    const r = v.slice(0, 200).map((x) => nbtEnJson(x, profondeur + 1, max));
    if (v.length > 200) r.push("… " + (v.length - 200) + " de plus");
    return r;
  }
  const o = {};
  for (const [k, x] of Object.entries(v)) o[k] = nbtEnJson(x, profondeur + 1, max);
  return o;
}

export const uuidDe = (a) => {
  if (!Array.isArray(a) || a.length !== 4) return typeof a === "string" ? a : null;
  const h = a.map((n) => (n >>> 0).toString(16).padStart(8, "0")).join("");
  return h.slice(0, 8) + "-" + h.slice(8, 12) + "-" + h.slice(12, 16) + "-" + h.slice(16, 20) + "-" + h.slice(20);
};
export const court = (id) => String(id == null ? "" : id).replace(/^minecraft:/, "");

// ------------------------------------------------------------------ régions

// Un chunk d'un fichier de région (.mca), décompressé : k = (cz & 31) * 32 + (cx & 31).
export function morceau(region, k) {
  if (!region || region.length < 8192) return null;
  const d = new DataView(region.buffer, region.byteOffset, region.byteLength);
  const loc = d.getUint32(4 * k), debut = (loc >>> 8) * 4096;
  if (!debut || debut + 5 > region.length) return null;
  const longueur = d.getUint32(debut), sorte = region[debut + 4];
  const brut = region.subarray(debut + 5, Math.min(region.length, debut + 4 + longueur));
  try {
    if (sorte === 2) return new Uint8Array(inflateSync(brut, { maxOutputLength: NBT_MAX }));
    if (sorte === 3) return brut;
  } catch (e) { return null; }
  return null;
}
// Date d'écriture de chaque chunk (en-tête de la région, secondes) : utile pour « quand a-t-on touché ici ».
export function dateMorceau(region, k) {
  if (!region || region.length < 8192) return null;
  const s = new DataView(region.buffer, region.byteOffset, region.byteLength).getUint32(4096 + 4 * k);
  return s ? s * 1000 : null;
}

export const DIMS = ["overworld", "the_nether", "the_end"];
export function dimension(v) {
  const c = String(v || "overworld").toLowerCase().replace(/^minecraft:/, "").replace(/^nether$/, "the_nether").replace(/^end$/, "the_end");
  return DIMS.includes(c) ? c : null;
}

// Chemin d'un fichier de région : rangement 26.x (dimensions/minecraft/<dim>/), puis les anciens
// (DIM-1, DIM1, et les dossiers séparés world_nether / world_the_end de Paper).
export function cheminRegion(fichiers, monde, dim, sorte, rx, rz) {
  const nom = sorte + "/r." + rx + "." + rz + ".mca";
  const candidats = [monde + "/dimensions/minecraft/" + dim + "/" + nom];
  if (dim === "overworld") candidats.push(monde + "/" + nom);
  if (dim === "the_nether") candidats.push(monde + "/DIM-1/" + nom, monde + "_nether/DIM-1/" + nom);
  if (dim === "the_end") candidats.push(monde + "/DIM1/" + nom, monde + "_the_end/DIM1/" + nom);
  return candidats.find((c) => fichiers[c]) || null;
}

// Entrée de palette : { Name, Properties } jusqu'à 1.21, { id, properties } ou { "": nom } sur 26.x.
export function etatPalette(p) {
  if (typeof p === "string") return { nom: court(p), props: null };
  const nom = court(p && (p.Name || p.id || p[""]) || "air");
  const props = p && (p.Properties || p.properties);
  return { nom, props: props && typeof props === "object" && Object.keys(props).length ? props : null };
}
export const texteEtat = (e, avecProps = true) =>
  avecProps && e.props ? e.nom + "[" + Object.entries(e.props).map(([k, v]) => k + "=" + v).join(",") + "]" : e.nom;

// « minecraft:oak_stairs[facing=north] », tel que le serveur l'écrit en direct.
export function etatTexte(t) {
  const m = /^([^[]+)(?:\[(.*)\])?$/.exec(t);
  return { nom: court(m ? m[1] : t), props: m && m[2] ? Object.fromEntries(m[2].split(",").map((x) => x.split("="))) : null };
}

// NBT en texte (SNBT), que rend « data get » : les mêmes valeurs que lireNbt, les longs en nombres.
export function lireSnbt(t) {
  let i = 0;
  const blanc = () => { while (/\s/.test(t[i] || "")) i++; };
  const attendre = (c) => { blanc(); if (t[i] !== c) throw new Error("SNBT illisible au caractère " + i); i++; };
  const chaine = () => {
    const fin = t[i++];
    let r = "";
    while (i < t.length && t[i] !== fin) {
      if (t[i] !== "\\") { r += t[i++]; continue; }
      const c = t[i + 1], h = { x: 2, u: 4, U: 8 }[c];
      i += 2;
      if (h) { r += String.fromCodePoint(parseInt(t.slice(i, i + h), 16)); i += h; } else r += { n: "\n", t: "\t", r: "\r", b: "\b", f: "\f", s: " " }[c] || c;
    }
    i++;
    return r;
  };
  const mot = () => { const d = i; while (i < t.length && !/[\s,:\]}]/.test(t[i])) i++; if (d === i) throw new Error("SNBT illisible au caractère " + i); return t.slice(d, i); };
  const liste = (lire) => { const r = []; blanc(); while (t[i] !== "]") { r.push(lire()); blanc(); if (t[i] === ",") { i++; blanc(); } else if (t[i] !== "]") throw new Error("SNBT illisible au caractère " + i); } i++; return r; };
  const valeur = (niveau = 0) => {
    if (niveau > 128) throw new Error("SNBT trop profond");
    blanc();
    if (t[i] === "{") {
      const o = Object.create(null);
      i++; blanc();
      while (t[i] !== "}") {
        const cle = t[i] === '"' || t[i] === "'" ? chaine() : mot();
        attendre(":");
        o[cle] = valeur(niveau + 1);
        blanc();
        if (t[i] === ",") { i++; blanc(); } else if (t[i] !== "}") throw new Error("SNBT illisible au caractère " + i);
      }
      i++;
      return o;
    }
    if (t[i] === "[") { i++; if (/^[BIL];/.test(t.slice(i, i + 2))) i += 2; return liste(() => valeur(niveau + 1)); }
    if (t[i] === '"' || t[i] === "'") return chaine();
    const m = mot();
    if (m === "true" || m === "false") return m === "true" ? 1 : 0;
    return /^[+-]?(\d+\.?\d*|\.\d+)(e[+-]?\d+)?[bslfd]?$/i.test(m) ? parseFloat(m) : m;
  };
  return valeur();
}

// Valeur n° i d'un tableau de longs tassés (sans chevauchement, depuis 1.16).
function valeurTassee(o, bits, i) {
  const parLong = Math.floor(64 / bits), l = Math.floor(i / parLong), dec = (i - l * parLong) * bits, masque = (1 << bits) - 1;
  const p = l * 8;
  if (p + 8 > o.length) return 0;
  const hi = ((o[p] << 24) | (o[p + 1] << 16) | (o[p + 2] << 8) | o[p + 3]) >>> 0;
  const lo = ((o[p + 4] << 24) | (o[p + 5] << 16) | (o[p + 6] << 8) | o[p + 7]) >>> 0;
  if (dec + bits <= 32) return (lo >>> dec) & masque;
  if (dec >= 32) return (hi >>> (dec - 32)) & masque;
  return ((lo >>> dec) | (hi << (32 - dec))) & masque;
}

// Les sections lisibles d'un chunk : Y → { etats (palette), indice(x, y, z), biome(x, y, z) }.
export function sectionsDe(chunk) {
  const r = new Map();
  for (const s of (chunk && chunk.sections) || []) {
    if (!s || !Number.isInteger(s.Y) || s.Y < -128 || s.Y > 127) continue;
    const bs = s.block_states;
    if (!bs || !Array.isArray(bs.palette) || !bs.palette.length) continue;
    const etats = bs.palette.map(etatPalette);
    const bits = Math.max(4, Math.ceil(Math.log2(etats.length)));
    const data = etats.length > 1 && bs.data instanceof Longs ? bs.data.octets : null;
    const b = s.biomes || {};
    const biomes = Array.isArray(b.palette) ? b.palette.map((x) => court(typeof x === "string" ? x : x && (x.Name || x.id || x[""]))) : ["?"];
    const bitsB = biomes.length > 1 ? Math.ceil(Math.log2(biomes.length)) : 0;
    const dataB = biomes.length > 1 && b.data instanceof Longs ? b.data.octets : null;
    r.set(s.Y, {
      etats,
      indice: (x, y, z) => (data ? valeurTassee(data, bits, (y << 8) | (z << 4) | x) : 0),
      biome: (x, y, z) => (dataB ? biomes[valeurTassee(dataB, bitsB, ((y >> 2) << 4) | ((z >> 2) << 2) | (x >> 2))] || "?" : biomes[0]),
    });
  }
  return r;
}

export const AIRS = new Set(["air", "cave_air", "void_air"]);

// ------------------------------------------------------------------ objets

export const nombre = (v, defaut = 0) => (Number.isFinite(v) ? v : defaut);

// Un texte écrit par un joueur tient sur une ligne : ni retour à la ligne, ni caractère invisible.
export const uneLigne = (t) => String(t == null ? "" : t).replace(/[\u0000-\u001f\u007f-\u009f\u200b\u200e\u200f\u2028-\u202e\u2060-\u2069\ufeff]+/g, " ");
// Texte d'un composant de texte Minecraft (chaîne, JSON ou composé), sans mise en forme.
export const texteMc = (v) => uneLigne(texteBrutMc(v));
function texteBrutMc(v, profondeur = 0) {
  if (v == null || profondeur > 5) return "";
  if (typeof v === "string") {
    if (/^[{["]/.test(v)) { try { return texteBrutMc(JSON.parse(v), profondeur + 1); } catch (e) {} }
    return v;
  }
  if (Array.isArray(v)) return v.map((x) => texteBrutMc(x, profondeur + 1)).join("");
  if (typeof v === "object") {
    const t = typeof v.text === "string" ? v.text : typeof v[""] === "string" ? v[""] : typeof v.translate === "string" ? v.translate : "";
    return t + (Array.isArray(v.extra) ? v.extra.map((x) => texteBrutMc(x, profondeur + 1)).join("") : "");
  }
  return String(v);
}

// Les piles contenues dans un objet (boîte de Shulker, sac) : format 1.20.5+ ou ancien.
export function contenuObjet(p) {
  const c = (p && p.components) || {};
  const r = [];
  for (const e of Array.isArray(c["minecraft:container"]) ? c["minecraft:container"] : []) if (e && e.item) r.push(e.item);
  for (const e of Array.isArray(c["minecraft:bundle_contents"]) ? c["minecraft:bundle_contents"] : []) if (e) r.push(e);
  const ancien = p && p.tag && p.tag.BlockEntityTag && p.tag.BlockEntityTag.Items;
  if (Array.isArray(ancien)) r.push(...ancien);
  return r;
}

// Une pile en une ligne : « diamond_pickaxe ×1 [efficiency 5, mending 1] « Pioche » (usure 12/1561) ».
export function objetTexte(p) {
  if (!p || typeof p.id !== "string" || /(^|:)air$/.test(p.id)) return null;
  const c = p.components || {};
  let t = court(p.id) + " ×" + nombre(p.count, nombre(p.Count, 1));
  const ench = [];
  for (const cle of ["minecraft:enchantments", "minecraft:stored_enchantments"]) {
    const e = c[cle];
    const niveaux = e && typeof e === "object" ? (e.levels && typeof e.levels === "object" ? e.levels : e) : null;
    if (niveaux) for (const [k, n] of Object.entries(niveaux)) if (Number.isFinite(n)) ench.push(court(k) + " " + n);
  }
  for (const e of (p.tag && (p.tag.Enchantments || p.tag.StoredEnchantments)) || []) if (e && e.id) ench.push(court(e.id) + " " + nombre(e.lvl));
  if (ench.length) t += " [" + ench.join(", ") + "]";
  const nom = c["minecraft:custom_name"] != null ? texteMc(c["minecraft:custom_name"]) : p.tag && p.tag.display ? texteMc(p.tag.display.Name) : "";
  if (nom) t += " « " + nom.slice(0, 60) + " »";
  const degats = nombre(c["minecraft:damage"], p.tag ? nombre(p.tag.Damage) : 0);
  if (degats > 0) t += " (usure " + degats + (Number.isFinite(c["minecraft:max_damage"]) ? "/" + c["minecraft:max_damage"] : "") + ")";
  const potion = c["minecraft:potion_contents"];
  if (potion && potion.potion) t += " (" + court(potion.potion) + ")";
  const dedans = contenuObjet(p);
  if (dedans.length) t += " { " + resumeObjets(dedans) + " }";
  return t;
}

// Une liste de piles résumée : mêmes objets additionnés (« cobblestone ×320, iron_ingot ×12 »).
export function resumeObjets(liste, max = 40) {
  const simples = new Map(), autres = [];
  for (const p of Array.isArray(liste) ? liste : []) {
    if (!p || typeof p.id !== "string" || /(^|:)air$/.test(p.id)) continue;
    const c = p.components || {};
    const simple = !Object.keys(c).some((k) => k !== "minecraft:repair_cost") && !p.tag;
    if (simple) simples.set(court(p.id), (simples.get(court(p.id)) || 0) + nombre(p.count, nombre(p.Count, 1)));
    else { const t = objetTexte(p); if (t) autres.push(t); }
  }
  const tout = [...[...simples].sort((a, b) => b[1] - a[1]).map(([id, n]) => id + " ×" + n), ...autres];
  return tout.length > max ? tout.slice(0, max).join(", ") + ", … " + (tout.length - max) + " de plus" : tout.join(", ") || "vide";
}

// Le même objet est-il dans cette pile (ou dans ce qu'elle contient) ? Renvoie le nombre trouvé.
export function compterObjet(p, motif) {
  if (!p || typeof p.id !== "string") return 0;
  let n = motif.test(court(p.id)) ? nombre(p.count, nombre(p.Count, 1)) : 0;
  for (const q of contenuObjet(p)) n += compterObjet(q, motif);
  return n;
}

// « * » vaut n'importe quelle suite de caractères. Les bouts se cherchent dans l'ordre, sans revenir en
// arrière.
export function motifEtoiles(motif) {
  const bouts = motif.split("*"), debut = bouts.shift(), fin = bouts.pop(), milieu = bouts.filter(Boolean);
  return { test: (t) => {
    if (fin === undefined) return t === debut;
    if (t.length < debut.length + fin.length || !t.startsWith(debut) || !t.endsWith(fin)) return false;
    let i = debut.length;
    for (const b of milieu) {
      const p = t.indexOf(b, i);
      if (p < 0) return false;
      i = p + b.length;
    }
    return i <= t.length - fin.length;
  } };
}
// Un id tapé par Claude (« spawner », « minecraft:chest », « *_bed ») en motif.
export function motifId(id) {
  const t = court(String(id || "").trim().toLowerCase());
  if (!t || !/^[a-z0-9_*.\/-]+$/.test(t)) return null;
  return motifEtoiles(t);
}
