// Lecture d'un monde Palworld (serveur dédié) pour la page publique d'un serveur. Rien n'est jamais réécrit.
//
// Formats :
// - un .sav = en-tête de 12 octets (taille décompressée u32, taille compressée u32, « PlM » ou « PlZ », puis la sorte :
//   0x31 une compression, 0x32 deux), précédé de 12 octets « CNK » sur certaines versions. PlM = Oodle Kraken, PlZ = zlib ;
// - dedans, un fichier GVAS d'Unreal Engine 5, lu avec les règles de palworld-save-tools (cheahjs, MIT) ;
// - RawData des personnages : des propriétés ; des guildes et des bases : des champs à la suite (rawdata/group.py,
//   base_camp.py).
//
// ooz.wasm : décompresseur Kraken du paquet npm ooz-wasm 2.0.0 (SnosMe/ooz-wasm, GPL-3.0-or-later, d'après
// ooz de Powzix), sha256 be3ceea0fc7b4a9ea24715781ea55de9645964a8f2347a1b06c0c859a2eb4bcd.
// Un Worker ne compile pas de WebAssembly à la volée : le module est importé tel quel et instancié ici.

import oozWasm from "./ooz.wasm";
import { OBJETS, ATTAQUES, PASSIFS, EFFETS, ESPECES, TRAVAIL } from "./palworld-donnees.js";

// ------------------------------------------------------------------ décompression

// Un décompresseur par lecture de monde : sa mémoire (près de 64 Mo pour Level.sav) est rendue
// avec lui, au lieu de rester dans le Worker entre deux requêtes.
async function decompresseurOoz() {
  let memoire = null;
  const instance = await WebAssembly.instantiate(oozWasm, {
    a: {
      // emscripten_resize_heap : la mémoire grandit jusqu'à la taille demandée.
      a: (taille) => {
        taille >>>= 0;
        const avant = memoire.buffer.byteLength;
        if (taille <= avant) return 1;
        if (taille > 0x7fff0000) return 0;
        try { memoire.grow(Math.ceil((taille - avant) / 65536)); return 1; } catch (e) { return 0; }
      },
      // emscripten_memcpy_js
      b: (dest, src, n) => { new Uint8Array(memoire.buffer).copyWithin(dest, src, src + n); },
    },
  });
  const x = instance.exports || instance.instance.exports;
  memoire = x.c;
  x.d();   // constructeurs
  return { memoire, malloc: x.e, free: x.f, kraken: x.g, dernier: 0 };
}

// Un .sav vient du PC d'un joueur : abîmé, ou fabriqué. Tailles et nombres d'éléments sont donc bornés avant
// de réserver de la mémoire ou de boucler. TAILLE_MAX : le Worker a 128 Mo, un Level.sav ouvert en fait près
// de 50. ELEMENTS_MAX : éléments de listes et propriétés, pour le monde entier (un vrai de 870 pals en compte
// 325 000) ; au-delà, la lecture est abandonnée avec une erreur, pas rendue à moitié.
const TAILLE_MAX = 96 * 1024 * 1024;
const ELEMENTS_MAX = 2e6;
// Fichier ouvert et .sav gardés ensemble ; fichiers des joueurs : un vrai fait 2 Mo au plus.
const MEMOIRE_MAX = 104 * 1024 * 1024;
const JOUEUR_MAX = 16 * 1024 * 1024, JOUEURS_OCTETS = 256 * 1024 * 1024, JOUEURS_FICHIERS = 300;

// Le flux continue tant qu'il ne dépasse pas max octets.
const auPlus = (max) => new TransformStream({ transform(m, suite) {
  if ((max -= m.length) < 0) throw new Error("taille décompressée inattendue");
  suite.enqueue(m);
} });
// Un flux de zlib ouvert, qui doit faire exactement cette taille : écrit à mesure dans son tableau, sans
// copie de plus.
async function inflate(flux, taille) {
  const lecteur = flux.pipeThrough(new DecompressionStream("deflate")).pipeThrough(auPlus(taille)).getReader();
  const r = new Uint8Array(taille);
  let p = 0;
  for (;;) {
    const { done, value } = await lecteur.read();
    if (done) break;
    r.set(value, p);
    p += value.length;
  }
  if (p !== taille) throw new Error("taille décompressée inattendue");
  return r;
}

// Le GVAS d'un .sav. PlM : une vue sur la mémoire du décompresseur, valable jusqu'à
// la décompression suivante (pas de copie : Level.sav fait près de 50 Mo une fois ouvert).
export async function ouvrirSav(octets, ooz, max = TAILLE_MAX) {
  let d = 0;
  if (octets[8] === 0x43 && octets[9] === 0x4e && octets[10] === 0x4b) d = 12;   // « CNK »
  if (octets.length < d + 12) throw new Error("fichier trop court");
  const v = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  const brut = v.getUint32(d, true), comp = v.getUint32(d + 4, true);
  const magie = String.fromCharCode(octets[d + 8], octets[d + 9], octets[d + 10]), sorte = octets[d + 11];
  const donnees = octets.subarray(d + 12, d + 12 + comp);
  if (magie !== "PlZ" && magie !== "PlM") throw new Error("pas une sauvegarde Palworld (" + magie + ")");
  if (brut > max || brut + octets.length > MEMOIRE_MAX) throw new Error("sauvegarde trop grosse pour être lue ici (" + brut + " octets annoncés)");
  if (magie === "PlZ") {
    if (sorte !== 0x32) return inflate(new Response(donnees).body, brut);
    // Anciennes versions du jeu : zlib deux fois, et « comp » est la taille d'après la première
    // décompression, pas celle des données du fichier, qui vont donc jusqu'au bout.
    if (comp > max) throw new Error("sauvegarde trop grosse pour être lue ici (" + comp + " octets annoncés)");
    return inflate(new Response(octets.subarray(d + 12)).body.pipeThrough(new DecompressionStream("deflate")).pipeThrough(auPlus(comp)), brut);
  }
  const o = ooz || await decompresseurOoz();
  if (o.dernier) { o.free(o.dernier); o.dernier = 0; }
  const src = o.malloc(donnees.length);
  if (!src) throw new Error("mémoire insuffisante pour ouvrir la sauvegarde");
  new Uint8Array(o.memoire.buffer).set(donnees, src);
  const dst = o.malloc(brut + 64);
  if (!dst) { o.free(src); throw new Error("mémoire insuffisante pour ouvrir la sauvegarde"); }
  const n = o.kraken(src, donnees.length, dst, brut);
  o.free(src);
  o.dernier = dst;
  if (n !== brut) throw new Error("décompression Oodle ratée (" + n + ")");
  return new Uint8Array(o.memoire.buffer, dst, brut);
}

// ------------------------------------------------------------------ GVAS

// Indices de type (comme PALWORLD_TYPE_HINTS) : structure des clés et valeurs de map.
const INDICES = {
  ".worldSaveData.CharacterSaveParameterMap.Key": "StructProperty",
  ".worldSaveData.CharacterSaveParameterMap.Value": "StructProperty",
  ".worldSaveData.GroupSaveDataMap.Key": "Guid",
  ".worldSaveData.GroupSaveDataMap.Value": "StructProperty",
  ".worldSaveData.BaseCampSaveData.Key": "Guid",
  ".worldSaveData.BaseCampSaveData.Value": "StructProperty",
  ".worldSaveData.BaseCampSaveData.Value.ModuleMap.Value": "StructProperty",
  // Conteneurs d'objets (inventaires, coffres…) : clé { ID: Guid }.
  ".worldSaveData.ItemContainerSaveData.Key": "StructProperty",
  ".worldSaveData.ItemContainerSaveData.Value": "StructProperty",
};

const hex8 = (n) => (n >>> 0).toString(16).toUpperCase().padStart(8, "0");
export const GUID_NUL = "00000000000000000000000000000000";

class Lecteur {
  constructor(octets, garder, budget) {
    this.o = octets;
    this.v = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
    this.p = 0;
    this.fin = octets.length;       // fin de la propriété en cours : rien n'est lu au-delà
    this.garder = garder || null;   // chemin → faut-il lire cette propriété (sinon sautée)
    this.budget = budget || { reste: ELEMENTS_MAX };   // éléments et propriétés encore permis
  }
  // Avance de n octets et rend la position d'avant.
  avance(n) { const p = this.p; if (!(p + n <= this.fin)) throw new RangeError("fin des données"); this.p = p + n; return p; }
  u8() { return this.o[this.avance(1)]; }
  // Nombre d'éléments annoncé par le fichier. Chacun prend au moins un octet : il ne peut pas
  // dépasser ce qui reste à lire, ni faire passer le monde au-delà de ELEMENTS_MAX.
  compte(n) {
    if (n > this.fin - this.p) throw new RangeError("liste plus longue que le fichier");
    if ((this.budget.reste -= n) < 0) throw new RangeError("trop d'éléments dans ce fichier");
    return n;
  }
  i16() { return this.v.getInt16(this.avance(2), true); }
  u16() { return this.v.getUint16(this.avance(2), true); }
  i32() { return this.v.getInt32(this.avance(4), true); }
  u32() { return this.v.getUint32(this.avance(4), true); }
  i64() { return Number(this.v.getBigInt64(this.avance(8), true)); }
  u64() { return Number(this.v.getBigUint64(this.avance(8), true)); }
  f32() { return this.v.getFloat32(this.avance(4), true); }
  f64() { return this.v.getFloat64(this.avance(8), true); }
  // Guid : quatre u32 en hexadécimal majuscule, comme les noms de fichiers des joueurs.
  guid() { const p = this.avance(16); return hex8(this.v.getUint32(p, true)) + hex8(this.v.getUint32(p + 4, true)) + hex8(this.v.getUint32(p + 8, true)) + hex8(this.v.getUint32(p + 12, true)); }
  guidOpt() { if (this.u8()) this.p += 16; }
  fstring() {
    const n = this.i32();
    if (n === 0) return "";
    if (Math.abs(n) > 1024 && (this.budget.reste -= Math.abs(n) >> 4) < 0) throw new RangeError("trop de texte dans ce fichier");
    if (n > 0) {
      if (n > 1 << 20) throw new Error("chaîne trop longue");
      const p = this.avance(n);
      let s = "";
      for (let i = p; i < p + n - 1; i++) s += String.fromCharCode(this.o[i]);
      return s;
    }
    const m = -n;
    if (m > 1 << 20) throw new Error("chaîne trop longue");
    const p = this.avance(2 * m);
    let s = "";
    for (let i = 0; i < m - 1; i++) s += String.fromCharCode(this.v.getUint16(p + 2 * i, true));
    return s;
  }

  entete() {
    if (this.i32() !== 0x53415647) throw new Error("pas un fichier GVAS");
    const version = this.i32();
    this.i32();
    if (version >= 3) this.i32();
    this.p += 6 + 4;
    this.fstring();
    this.i32();
    const n = this.u32();
    this.p += 20 * n;
    this.fstring();
  }

  proprietes(chemin) {
    const o = Object.create(null);   // les noms viennent du fichier
    for (;;) {
      const nom = this.fstring();
      if (nom === "None") return o;
      this.compte(1);
      const type = this.fstring();
      const taille = this.u64();
      const v = this.propriete(type, taille, chemin + "." + nom);
      if (v !== undefined) o[nom] = v;
    }
  }

  // Une propriété dont l'en-tête (nom, type, taille) vient d'être lu. Les conteneurs qu'on ne
  // garde pas, ou qu'on ne sait pas lire, sont sautés d'après leur taille.
  propriete(type, taille, chemin) {
    switch (type) {
      case "BoolProperty": { const b = this.u8() !== 0; this.guidOpt(); return b; }
      case "IntProperty": this.guidOpt(); return this.i32();
      case "UInt32Property": this.guidOpt(); return this.u32();
      case "Int64Property": this.guidOpt(); return this.i64();
      case "UInt64Property": this.guidOpt(); return this.u64();
      case "Int16Property": this.guidOpt(); return this.i16();
      case "UInt16Property": this.guidOpt(); return this.u16();
      case "Int8Property": this.guidOpt(); return this.v.getInt8(this.avance(1));
      case "FloatProperty": this.guidOpt(); return this.f32();
      case "DoubleProperty": this.guidOpt(); return this.f64();
      case "StrProperty": case "NameProperty": this.guidOpt(); return this.fstring();
      case "EnumProperty": this.fstring(); this.guidOpt(); return this.dans(taille, () => this.fstring());
      case "ByteProperty": {
        const enumNom = this.fstring();
        this.guidOpt();
        return this.dans(taille, () => (enumNom === "None" && taille === 1 ? this.u8() : this.fstring()));
      }
      case "StructProperty": {
        const st = this.fstring();
        this.p += 16;
        this.guidOpt();
        return this.conteneur(taille, chemin, () => this.structure(st, chemin));
      }
      case "ArrayProperty": {
        const t = this.fstring();
        this.guidOpt();
        return this.conteneur(taille, chemin, () => this.tableau(t, taille, chemin));
      }
      case "MapProperty": {
        const kt = this.fstring(), vt = this.fstring();
        this.guidOpt();
        return this.conteneur(taille, chemin, () => this.map(kt, vt, chemin));
      }
      case "SetProperty": {
        const t = this.fstring();
        this.guidOpt();
        return this.conteneur(taille, chemin, () => {
          this.u32();
          const n = this.compte(this.u32()), l = [];
          for (let i = 0; i < n; i++) l.push(this.valeur(t, chemin + ".Value", "Guid"));
          return l;
        });
      }
      default:
        this.guidOpt();
        this.p += taille;
        return undefined;
    }
  }

  // lire() ne sort pas des « taille » octets annoncés, et la lecture reprend juste après eux.
  dans(taille, lire) {
    const debut = this.avance(taille), apres = this.p, fin = this.fin;
    this.p = debut;
    this.fin = apres;
    try { return lire(); }
    finally { this.p = apres; this.fin = fin; }
  }

  conteneur(taille, chemin, lire) {
    if (this.garder && !this.garder(chemin)) { this.avance(taille); return undefined; }
    return this.dans(taille, () => { try { return lire(); } catch (e) { return undefined; } });
  }

  structure(st, chemin) {
    switch (st) {
      case "Vector": case "Rotator": return { x: this.f64(), y: this.f64(), z: this.f64() };
      case "Quat": return { x: this.f64(), y: this.f64(), z: this.f64(), w: this.f64() };
      case "Vector2D": return { x: this.f64(), y: this.f64() };
      case "LinearColor": return { r: this.f32(), g: this.f32(), b: this.f32(), a: this.f32() };
      case "Color": { const c = { b: this.u8(), g: this.u8(), r: this.u8(), a: this.u8() }; return c; }
      case "Guid": return this.guid();
      case "DateTime": case "Timespan": return this.i64();
      case "IntPoint": return { x: this.i32(), y: this.i32() };
      case "IntVector": return { x: this.i32(), y: this.i32(), z: this.i32() };
      default: return this.proprietes(chemin);
    }
  }

  tableau(t, taille, chemin) {
    let n = this.u32();
    if (t === "ByteProperty" && taille === n + 4) {
      const p = this.avance(n);
      return this.o.subarray(p, p + n);
    }
    n = this.compte(n);
    if (t === "StructProperty") {
      const nom = this.fstring();
      this.fstring();
      this.u64();
      const st = this.fstring();
      this.p += 17;
      const l = [];
      for (let i = 0; i < n; i++) l.push(this.structure(st, chemin + "." + nom));
      return l;
    }
    const l = [];
    for (let i = 0; i < n; i++) l.push(this.valeur(t, chemin, null));
    return l;
  }

  map(kt, vt, chemin) {
    this.u32();
    const n = this.compte(this.u32()), l = [];
    for (let i = 0; i < n; i++) {
      const k = this.valeur(kt, chemin + ".Key", "Guid");
      const v = this.valeur(vt, chemin + ".Value", "StructProperty");
      l.push([k, v]);
    }
    return l;
  }

  // Valeur sans en-tête (élément de tableau, clé ou valeur de map).
  valeur(t, chemin, structureParDefaut) {
    switch (t) {
      case "StructProperty": {
        const st = INDICES[chemin] || structureParDefaut || "StructProperty";
        return st === "StructProperty" ? this.proprietes(chemin) : this.structure(st, chemin);
      }
      case "EnumProperty": case "NameProperty": case "StrProperty": return this.fstring();
      case "IntProperty": return this.i32();
      case "UInt32Property": return this.u32();
      case "Int64Property": return this.i64();
      case "UInt64Property": return this.u64();
      case "FloatProperty": return this.f32();
      case "DoubleProperty": return this.f64();
      case "BoolProperty": return this.u8() !== 0;
      case "ByteProperty": return this.u8();
      default: throw new Error("type de valeur inconnu : " + t);
    }
  }
}

// Les conteneurs illisibles sont sautés un à un, mais pas un monde qui dépasse la borne.
const verifierBudget = (b) => { if (b.reste < 0) throw new Error("trop d'éléments dans ce fichier : lecture abandonnée"); };

// Fichier GVAS complet : ses propriétés (garder : quelles propriétés-conteneurs lire).
export function lireGvas(octets, garder, budget) {
  const l = new Lecteur(octets, garder, budget);
  l.entete();
  const p = l.proprietes("");
  verifierBudget(l.budget);
  return p;
}

// Liste de paires [clé, valeur] d'une map → objet (clés en chaînes).
const objetDe = (paires) => Object.fromEntries((paires || []).map(([k, v]) => [String(k), v]));

// ------------------------------------------------------------------ données brutes (RawData)

function personnage(raw, budget) {
  try { return new Lecteur(raw, null, budget).proprietes(".worldSaveData.CharacterSaveParameterMap.Value.RawData").SaveParameter || null; }
  catch (e) { return null; }
}

// Guildes (d'après rawdata/group.py). Les membres se lisent dans la liste des personnages du groupe : la
// seule partie dont la forme n'a pas changé entre les versions du jeu.
function groupe(raw, type) {
  const g = { membres: [] };
  if (!(raw instanceof Uint8Array)) { g.erreur = true; return g; }   // RawData absent ou illisible
  const r = new Lecteur(raw);
  try {
    g.id = r.guid();
    g.nomGroupe = r.fstring();
    const n = r.u32();
    if (n > 100000) throw new Error("liste trop longue");
    for (let i = 0; i < n; i++) {
      const uid = r.guid();
      r.p += 16;
      if (uid !== GUID_NUL) g.membres.push(uid);
    }
    if (type !== "EPalGroupType::Guild" && type !== "EPalGroupType::IndependentGuild") return g;
    const debut = r.p;
    // 1.0 : un entier de plus avant les bases et après ; avant : rien. On garde la forme qui se
    // lit jusqu'au nom sans incohérence.
    for (const nouvelle of [true, false]) {
      try {
        r.p = debut;
        r.u8();
        if (nouvelle) r.u32();
        const nb = r.u32();
        if (nb > 1000) throw new Error("bases");
        const bases = [];
        for (let i = 0; i < nb; i++) bases.push(r.guid());
        if (nouvelle) r.u32();
        const niveau = r.i32();
        if (niveau < 0 || niveau > 1000) throw new Error("niveau");
        const nm = r.u32();
        if (nm > 10000) throw new Error("points");
        r.p += 16 * nm;
        const nom = r.fstring();
        if (nom.length > 200 || /[\u0000-\u001f]/.test(nom)) throw new Error("nom");
        const admin = r.p + 16 <= raw.length ? r.guid() : null;
        if (admin && admin !== GUID_NUL && !g.membres.includes(admin)) throw new Error("admin");
        Object.assign(g, { bases, niveauBase: niveau, nom, admin });
        return g;
      } catch (e) { /* l'autre forme */ }
    }
    g.erreur = true;
  } catch (e) { g.erreur = true; }
  return g;
}

// Bases (rawdata/base_camp.py) : nom, position, rayon, guilde.
function base(raw) {
  const b = {};
  if (!(raw instanceof Uint8Array)) { b.erreur = true; return b; }   // RawData absent ou illisible
  const r = new Lecteur(raw);
  try {
    b.id = r.guid();
    b.nom = r.fstring();
    b.etat = r.u8();
    r.p += 32;   // rotation (quaternion)
    b.position = { x: r.f64(), y: r.f64(), z: r.f64() };
    r.p += 24;   // échelle
    b.rayon = r.f32();
    b.guilde = r.guid();
  } catch (e) { b.erreur = true; }
  return b;
}

// Objet posé dans le monde (MapObjectSaveData.Model.RawData) : sa base et qui l'a construit.
function objet(raw) {
  if (!(raw instanceof Uint8Array) || raw.length < 216) return null;
  const r = new Lecteur(raw);
  r.p = 32;
  const baseId = r.guid();
  r.p = 64 + 8 + 80 + 48;
  return { base: baseId, par: r.guid() };
}

// ------------------------------------------------------------------ positions et temps

// Coordonnées du monde → celles de la carte du jeu. L'Arbre-Monde a sa propre carte, à une autre échelle
// (paldb.cc, treemap) : sa position porte alors carte: "arbre".
const ARBRE = { minX: 347351.5, maxX: 689148.5, minY: -818197, maxY: -476400, pas: 1335.144531, x0: -648.7, y0: 127.7 };
export function versCarte(p) {
  if (!p) return null;
  if (p.x >= ARBRE.minX && p.x <= ARBRE.maxX && p.y >= ARBRE.minY && p.y <= ARBRE.maxY)
    return { x: Math.round((p.y - ARBRE.minY) / ARBRE.pas - ARBRE.y0), y: Math.round((p.x - ARBRE.minX) / ARBRE.pas - ARBRE.x0), carte: "arbre" };
  return { x: Math.round((p.y - 158000) / 459), y: Math.round((p.x + 123888) / 459) };
}
const TICKS_1970 = 621355968000000000;
const dateTicks = (t) => (Number.isFinite(t) && t > TICKS_1970 ? Math.round((t - TICKS_1970) / 10000) : null);

// ------------------------------------------------------------------ le monde

// Identifiant d'espèce sans le préfixe des alphas (BOSS_) ni celui des pals d'événement.
export const especeDe = (id) => String(id || "?").replace(/^(boss|gym|raid|predator|summon)_/i, "");

const nombre = (x) => (typeof x === "number" && Number.isFinite(x) ? x : 0);
const niveauDe = (sp) => nombre(typeof sp.Level === "object" && sp.Level ? sp.Level.Value : sp.Level) || 1;
const texte = (x, max) => (typeof x === "string" ? x.slice(0, max || 40) : null);
const vraies = (paires) => (paires || []).filter(([, v]) => v === true || v > 0).map(([k]) => String(k));

// ------------------------------------------------------------------ pals et inventaires, comme en jeu

// Noms des tables de palworld-donnees.js en minuscules (le jeu écrit « BOSS_IceHorse_Dark »,
// « boss_icehorse_dark »… selon les versions).
let especesMin = null, travailMin = null;
const especeConnue = (code) => {
  if (!especesMin) {
    especesMin = new Map(Object.entries(ESPECES).map(([k, v]) => [k.toLowerCase(), v]));
    travailMin = new Map(Object.entries(TRAVAIL).map(([k, v]) => [k.toLowerCase(), v]));
  }
  const c = String(code || "").toLowerCase();
  return { stats: especesMin.get(c) || null, travail: travailMin.get(c) || "" };
};

// Confiance (amitié) : niveaux 0 à 10 d'après les points (paldb.cc, wiki du jeu).
const SEUILS_CONFIANCE = [0, 6000, 13000, 21000, 30000, 40000, 55000, 80000, 110000, 150000, 200000];
const niveauConfiance = (points) => { let n = 0; for (let i = 1; i < SEUILS_CONFIANCE.length; i++) if (points >= SEUILS_CONFIANCE[i]) n = i; return n; };

// Aptitudes au travail : nom du jeu → numéro de son icône (T_icon_palwork_NN de paldb.cc).
const TRAVAUX = { EmitFlame: 0, Watering: 1, Seeding: 2, GenerateElectricity: 3, Handcraft: 4, Collection: 5, Deforest: 6,
  Mining: 7, OilExtraction: 9, ProductMedicine: 8, Cool: 10, Transport: 11, MonsterFarm: 12 };

const finEnum = (x) => String(x || "").split("::").pop();

// Un pal comme sur son écran dans le jeu, calculé avec les formules de paldb.cc, vérifiées sur des pals du
// monde.
export function detailPal(sp) {
  const brutId = texte(sp.CharacterID, 60) || "?";
  const alpha = /^boss_/i.test(brutId);
  const espece = especeDe(brutId);
  const niveau = niveauDe(sp);
  const etoiles = Math.max(0, Math.min(4, nombre(sp.Rank) - 1));
  const ames = { pv: nombre(sp.Rank_HP), attaque: nombre(sp.Rank_Attack), defense: nombre(sp.Rank_Defence), travail: nombre(sp.Rank_CraftSpeed) };
  const confiance = niveauConfiance(nombre(sp.FriendshipPoint));
  const eveil = sp.bIsAwakening === true;
  const passifs = (Array.isArray(sp.PassiveSkillList) ? sp.PassiveSkillList : []).slice(0, 8).map((id) => {
    const p = PASSIFS[id];
    return { id: texte(id, 60), nom: p ? p[0] : null, rang: p ? p[1] : 0, effet: p ? p[2] : null };
  });
  const attaques = (Array.isArray(sp.EquipWaza) ? sp.EquipWaza : []).slice(0, 3).map((x) => {
    const id = finEnum(x), a = ATTAQUES[id];
    return { id: texte(id, 60), nom: a && a[0] ? a[0] : null, element: a ? a[1] : 0, puissance: a ? a[2] : 0 };
  });
  // Statistiques : base de l'espèce (celle de l'alpha pour un alpha), +10 % éveillé, bonus de confiance,
  // potentiel (0-100), étoiles (+5 % chacune), âmes (+3 % chacune), passifs.
  const connue = especeConnue(espece);
  let stats = null;
  const base = connue.stats && (alpha && Array.isArray(connue.stats[6]) ? connue.stats[6] : connue.stats);
  if (base) {
    const bonus = [0, 0, 0, 0];   // attaque, défense, travail, PV (en %)
    for (const p of passifs) { const e = EFFETS[p.id]; if (e) for (let i = 0; i < 4; i++) bonus[i] += e[i] || 0; }
    const ev = eveil ? 1.1 : 1, k = 1 + 0.05 * etoiles;
    const eff = (i) => base[i] * ev + (base[i + 3] || 0) * confiance;
    const iv = (x) => 1 + Math.max(0, Math.min(100, nombre(x))) * 0.003;
    stats = {
      pv: Math.floor((500 + 5 * niveau + Math.floor(eff(0) * niveau * 0.5 * iv(sp.Talent_HP))) * k * (1 + 0.03 * ames.pv) * (1 + bonus[3] / 100)),
      attaque: Math.floor((100 + Math.floor(eff(1) * niveau * 0.075 * iv(sp.Talent_Shot))) * k * (1 + 0.03 * ames.attaque) * (1 + bonus[0] / 100)),
      defense: Math.floor((50 + Math.floor(eff(2) * niveau * 0.075 * iv(sp.Talent_Defense))) * k * (1 + 0.03 * ames.defense) * (1 + bonus[1] / 100)),
      travail: Math.floor(70 * k * (1 + 0.03 * ames.travail) * (1 + bonus[2] / 100)),
    };
  }
  // Aptitudes : la condensation ajoute 1 à la meilleure (1 étoile), à la 2e (2), à la 3e (3), puis 1 à toutes
  // (4 étoiles) ; plus les niveaux gagnés (livres, passifs). 10 au plus.
  const travail = new Map();
  for (let i = 0; i + 3 <= connue.travail.length; i += 3) travail.set(+connue.travail.slice(i, i + 2), +connue.travail[i + 2]);
  const parNiveau = [...travail].sort((x, y) => y[1] - x[1]).map(([t]) => t);
  for (let i = 0; i < Math.min(3, etoiles, parNiveau.length); i++) travail.set(parNiveau[i], travail.get(parNiveau[i]) + 1);
  if (etoiles >= 4) for (const t of parNiveau) travail.set(t, travail.get(t) + 1);
  for (const x of Array.isArray(sp.GotWorkSuitabilityAddRankList) ? sp.GotWorkSuitabilityAddRankList : []) {
    const t = TRAVAUX[finEnum(x && x.WorkSuitability)];
    if (t !== undefined && nombre(x.Rank) > 0) travail.set(t, (travail.get(t) || 0) + nombre(x.Rank));
  }
  for (const p of passifs) {
    const m = /^WorkSuitabilityAddRank_([A-Za-z]+)_(\d)$/.exec(p.id || "");
    const t = m ? TRAVAUX[m[1]] : undefined;
    if (t !== undefined) travail.set(t, (travail.get(t) || 0) + +m[2]);
  }
  const genre = /female/i.test(String(sp.Gender || "")) ? "f" : /male/i.test(String(sp.Gender || "")) ? "m" : null;
  return {
    espece, alpha, niveau, surnom: texte(sp.NickName, 30), rare: !!sp.IsRarePal, genre, etoiles, eveil, confiance,
    stats, ames, passifs, attaques, travail: [...travail].filter(([, n]) => n > 0).map(([t, n]) => [t, Math.min(10, n)]).sort((a, b) => a[0] - b[0]),
  };
}

// Les objets d'un conteneur (inventaire, armes, armure, sacoche à nourriture) : RawData de chaque
// emplacement = numéro de l'emplacement, quantité, identifiant de l'objet (Palworld 1.0).
function contenu(c) {
  const objets = [];
  for (const s of (c && Array.isArray(c.Slots) ? c.Slots.slice(0, 1000) : [])) {
    const raw = s && s.RawData;
    if (!(raw instanceof Uint8Array) || raw.length < 12) continue;
    try {
      const r = new Lecteur(raw);
      const place = r.i32(), n = r.i32(), id = r.fstring();
      if (!id || n <= 0 || place < 0 || place > 500) continue;
      const o = OBJETS[id];
      objets.push({ s: place, n, id: texte(id, 60), nom: o && o[0] ? o[0] : null, icone: o ? o[1] : null, rarete: o ? o[2] : 0 });
    } catch (e) { /* emplacement illisible */ }
  }
  return { places: Math.min(500, Math.max(0, nombre(c && c.SlotNum))), objets: objets.sort((a, b) => a.s - b.s) };
}

// Points de statut du joueur (noms japonais du jeu) → libellés de l'écran de statut.
const STATUTS = [["最大HP", "PV max"], ["最大SP", "Endurance max"], ["攻撃力", "Attaque"], ["所持重量", "Poids max"], ["作業速度", "Vitesse de travail"],
  ["捕獲率", "Taux de capture"], ["移動速度アップ", "Vitesse de déplacement"], ["スタミナ消費軽減", "Économie d'endurance"], ["状態異常耐性", "Résistance aux altérations"],
  ["空腹率低減", "Faim ralentie"], ["食料腐敗低減", "Conservation des aliments"], ["滑空速度", "Vitesse de vol plané"], ["崖登り速度", "Vitesse d'escalade"],
  ["泳ぎ速度", "Vitesse de nage"], ["経験値ボーナス", "Bonus d'expérience"], ["パルスフィアホーミング", "Guidage des sphères"], ["虹パッシブ率", "Passifs arc-en-ciel"]];
function statuts(sp) {
  const points = (l) => Object.fromEntries((Array.isArray(l) ? l : []).map((x) => [String(x && x.StatusName), nombre(x && x.StatusPoint)]));
  const a = points(sp.GotStatusPointList), b = points(sp.GotExStatusPointList);
  return STATUTS.filter(([jp]) => jp in a || jp in b).map(([jp, nom]) => [nom, a[jp] || 0, b[jp] || 0]);
}

// Tout ce que la page montre d'un monde Palworld. lire(chemin) rend les octets d'un fichier du
// monde (« Level.sav », « Players/<UID>.sav »…) ou null.
export async function lireMondePalworld(lire, fichiers) {
  const ooz = await decompresseurOoz();
  const resultat = { joueurs: [], guildes: [], bases: [], pals: {}, constructions: {} };
  const budget = { reste: ELEMENTS_MAX };   // le même pour tous les fichiers du monde
  const table = () => Object.create(null);  // ses clés viennent des fichiers
  let fichiersJoueurs = 0, octetsJoueurs = JOUEURS_OCTETS;

  // Joueurs d'abord (petits fichiers) : le décompresseur ne garde que le dernier fichier ouvert.
  // conteneursDe : où sont ses objets et son équipe de pals (identifiants des conteneurs du monde).
  const parUid = table(), conteneursDe = table();
  for (const chemin of Object.keys(fichiers || {}).sort()) {
    const m = /^Players\/([0-9A-F]{32})\.sav$/i.exec(chemin);
    if (!m || ++fichiersJoueurs > JOUEURS_FICHIERS || octetsJoueurs <= 0) continue;
    const brut = await lire(chemin);
    if (!brut) continue;
    try {
      const ouvert = await ouvrirSav(brut, ooz, Math.min(JOUEUR_MAX, octetsJoueurs));
      octetsJoueurs -= ouvert.length;
      const sd = (lireGvas(ouvert, null, budget).SaveData) || {};
      const rec = sd.RecordData || {};
      const t = sd.LastTransform && sd.LastTransform.Translation;
      const inv = sd.InventoryInfo || {}, idDe = (x) => (x && typeof x.ID === "string" ? x.ID : null);
      conteneursDe[m[1].toUpperCase()] = {
        inventaire: idDe(inv.CommonContainerId), armes: idDe(inv.WeaponLoadOutContainerId), armure: idDe(inv.PlayerEquipArmorContainerId),
        nourriture: idDe(inv.FoodEquipContainerId), importants: idDe(inv.EssentialContainerId), equipe: idDe(sd.OtomoCharacterContainerId),
        box: idDe(sd.PalStorageContainerId),
      };
      parUid[m[1].toUpperCase()] = {
        uid: m[1].toUpperCase(),
        position: t ? versCarte(t) : null,
        derniere: dateTicks(sd.LastOnlineDateTime),
        plateforme: typeof sd.PlayerPlatform === "string" ? texte(sd.PlayerPlatform.split("::").pop(), 20) : null,
        technologies: (sd.UnlockedRecipeTechnologyNames || []).length,
        pointsTechno: nombre(sd.TechnologyPoint), pointsAnciens: nombre(sd.bossTechnologyPoint),
        captures: (rec.PalCaptureCount || []).reduce((s, [, n]) => s + nombre(n), 0),
        capturesParEspece: Object.fromEntries((rec.PalCaptureCount || []).map(([k, n]) => [String(k), nombre(n)])),
        paldeck: vraies(rec.PaldeckUnlockFlag),
        especesCapturees: nombre(rec.TribeCaptureCount),
        bossTours: vraies(rec.TowerBossDefeatFlag).length,
        boss: vraies(rec.NormalBossDefeatFlag).length,
        predateurs: nombre(rec.PredatorDefeatCount),
        effigies: vraies(rec.RelicObtainForInstanceFlag).length,
        notes: vraies(rec.NoteObtainForInstanceFlag).length,
        voyages: vraies(rec.FastTravelPointUnlockFlag).length,
        zones: vraies(rec.FindAreaFlagMap).length,
        donjons: nombre(rec.NormalDungeonClearCount) + nombre(rec.FixedDungeonClearCount),
        plateformes: nombre(rec.OilrigClearCount),
        camps: nombre(rec.CampConqueredCount),
        tresors: nombre(rec.FoundTreasureCount),
        peche: (rec.FishingCountMap || []).reduce((s, [, n]) => s + nombre(n), 0),
        fabrique: (rec.CraftItemCount || []).reduce((s, [, n]) => s + nombre(n), 0),
        arene: (rec.ArenaSoloClearCount || []).reduce((s, [, n]) => s + nombre(n), 0),
        mutations: nombre(rec.MutationCount),
        rangs: (rec.PalRankupCount || []).reduce((s, [, n]) => s + nombre(n), 0),
        fini: rec.bIsGameCleared === true,
        quetes: (sd.CompletedQuestArray_FullRelease || []).length,
      };
    } catch (e) { /* fichier d'un joueur illisible : il apparaît quand même par Level.sav */ }
  }

  const meta = fichiers && fichiers["LevelMeta.sav"] ? await lire("LevelMeta.sav") : null;
  if (meta) {
    try {
      const sd = (lireGvas(await ouvrirSav(meta, ooz), null, budget).SaveData) || {};
      resultat.nomMonde = texte(sd.WorldName, 60);
    } catch (e) { /* sans nom */ }
  }

  const level = await lire("Level.sav");
  if (!level) return resultat;
  const garder = (chemin) => {
    const m = /^\.worldSaveData\.([^.]+)/.exec(chemin);
    if (!m) return true;
    return ["CharacterSaveParameterMap", "GroupSaveDataMap", "BaseCampSaveData", "GameTimeSaveData", "MapObjectSaveData", "ItemContainerSaveData"].includes(m[1])
      && !/^\.worldSaveData\.MapObjectSaveData\.MapObjectSaveData\.(ConcreteModel|ModelMap|EffectMap)/.test(chemin)
      && !/\.Model\.(EffectMap|BuildProcess|Connector)/.test(chemin);
  };
  const w = (lireGvas(await ouvrirSav(level, ooz), garder, budget).worldSaveData) || {};

  const gt = w.GameTimeSaveData || {};
  resultat.jour = Math.floor(nombre(gt.GameDateTimeTicks) / 1e7 / 86400);
  resultat.heuresServeur = Math.round(nombre(gt.RealDateTimeTicks) / 1e7 / 3600);

  // Personnages : joueurs et pals.
  const joueurs = table(), especes = table(), palsParJoueur = table(), meilleurs = [];
  let total = 0, rares = 0, sansProprio = 0;
  for (const [cle, valeur] of w.CharacterSaveParameterMap || []) {
    const sp = personnage(valeur && valeur.RawData, budget);
    if (!sp) continue;
    if (sp.IsPlayer) {
      const uid = String(cle.PlayerUId || "");
      joueurs[uid] = { uid, nom: texte(sp.NickName, 40) || "?", niveau: niveauDe(sp), exp: nombre(sp.Exp), statuts: statuts(sp), pointsArene: nombre(sp.ArenaRankPoint) };
      continue;
    }
    total++;
    const brutId = texte(sp.CharacterID, 60) || "?";
    const alpha = /^boss_/i.test(brutId);
    const espece = especeDe(brutId);
    const e = especes[espece.toLowerCase()] || (especes[espece.toLowerCase()] = { id: espece, n: 0, alphas: 0, rares: 0, niveauMax: 0 });
    e.n++;
    if (alpha) e.alphas++;
    const niv = niveauDe(sp);
    if (niv > e.niveauMax) e.niveauMax = niv;
    if (sp.IsRarePal) { e.rares++; rares++; }
    const proprio = sp.OwnerPlayerUId && sp.OwnerPlayerUId !== GUID_NUL ? sp.OwnerPlayerUId : null;
    if (proprio) palsParJoueur[proprio] = (palsParJoueur[proprio] || 0) + 1;
    else sansProprio++;
    // sp gardé pour les pals d'un joueur : leur détail (fiche) n'est fait que pour ceux qu'elle montre.
    const place = sp.SlotId && sp.SlotId.ContainerId && typeof sp.SlotId.ContainerId.ID === "string"
      ? { conteneur: sp.SlotId.ContainerId.ID, index: nombre(sp.SlotId.SlotIndex) } : null;
    // Un pal mis au travail dans une base n'a plus de dresseur (il est à la guilde) : le dernier qui
    // l'a eu est le dernier de OldOwnerPlayerUIds. Il n'apparaît que dans le Paldex de sa fiche.
    const anciens = Array.isArray(sp.OldOwnerPlayerUIds) ? sp.OldOwnerPlayerUIds.filter((u) => typeof u === "string" && u !== GUID_NUL) : [];
    meilleurs.push({ espece, alpha, niveau: niv, nom: texte(sp.NickName, 30), rare: !!sp.IsRarePal, proprio, rang: nombre(sp.Rank),
      sp: proprio || anciens.length ? sp : null, place, anciens: proprio ? null : anciens });
  }
  verifierBudget(budget);
  // Les meilleurs pals de chacun (niveau, puis rang de fusion) : le premier lui sert d'avatar.
  const tri = (a, b) => b.niveau - a.niveau || b.rang - a.rang || a.alpha - b.alpha;
  const equipes = table();
  for (const p of meilleurs) if (p.proprio) (equipes[p.proprio] || (equipes[p.proprio] = [])).push(p);
  for (const uid of Object.keys(equipes)) equipes[uid] = equipes[uid].sort(tri).slice(0, 8);
  // Équipe du moment de chacun : les pals rangés dans son conteneur « Otomo » (5 places).
  const equipeDe = table();
  for (const [uid, c] of Object.entries(conteneursDe)) if (c.equipe) equipeDe[c.equipe] = uid;
  const equipesDuMoment = table();
  for (const p of meilleurs) {
    const uid = p.place && equipeDe[p.place.conteneur];
    if (uid && p.sp) (equipesDuMoment[uid] || (equipesDuMoment[uid] = [])).push(p);
  }
  // Où est chaque pal d'un joueur : son équipe, sa Palbox, sinon une base (ou ailleurs).
  const boxDe = table();
  for (const [uid, c] of Object.entries(conteneursDe)) if (c.box) boxDe[c.box] = uid;
  const lieuDe = (p) => !p.place ? null : equipeDe[p.place.conteneur] ? "equipe" : boxDe[p.place.conteneur] ? "box" : "base";
  // Détails pour la fiche : équipe du moment, puis les meilleurs pals ; tous ses pals pour le Paldex
  // (route /public/pals, une espèce à la fois).
  const details = new Map();
  const detail = (p) => { if (!details.has(p)) details.set(p, { ...detailPal(p.sp), place: p.place ? p.place.index : null, lieu: lieuDe(p) }); return details.get(p); };
  const fiches = table();
  const tousDe = table();
  const connus = new Set([...Object.keys(joueurs), ...Object.keys(parUid)]);
  for (const p of meilleurs) {
    const qui = p.proprio || (p.anciens || []).filter((u) => connus.has(u)).pop();
    if (qui && p.sp) (tousDe[qui] || (tousDe[qui] = [])).push(p);
  }
  for (const uid of new Set([...Object.keys(equipes), ...Object.keys(equipesDuMoment), ...Object.keys(tousDe)])) {
    fiches[uid] = {
      equipe: (equipesDuMoment[uid] || []).sort((a, b) => a.place.index - b.place.index).slice(0, 5).map(detail),
      // Ses meilleurs pals hors de l'équipe (déjà montrée au-dessus).
      meilleurs: (equipes[uid] || []).filter((p) => p.sp && !(equipesDuMoment[uid] || []).includes(p)).map(detail),
      tous: (tousDe[uid] || []).sort(tri).map(detail),
    };
  }
  const sansSp = ({ sp, place, anciens, ...p }) => p;
  for (const uid of Object.keys(equipes)) equipes[uid] = equipes[uid].map(sansSp);
  resultat.pals = {
    total, rares, sauvages: sansProprio,
    especes: Object.values(especes).sort((a, b) => b.n - a.n),
    meilleurs: meilleurs.slice().sort(tri).slice(0, 12).map(sansSp),
  };
  // Inventaires : objets, armes, armure et nourriture de chacun.
  const conteneurs = new Map();
  for (const [k, v] of w.ItemContainerSaveData || []) if (k && typeof k.ID === "string") conteneurs.set(k.ID, v);
  const lus = new Map();   // un conteneur ne se lit qu'une fois
  for (const [uid, c] of Object.entries(conteneursDe)) {
    const lire = (id) => { if (!lus.has(id)) lus.set(id, contenu(id ? conteneurs.get(id) : null)); return lus.get(id); };
    const importants = lire(c.importants).objets;
    const compte = (motif) => importants.filter((o) => motif.test(o.id)).length;
    const inventaire = lire(c.inventaire);
    (fiches[uid] || (fiches[uid] = { equipe: [], meilleurs: [] })).inventaire = {
      argent: inventaire.objets.filter((o) => o.id === "Money").reduce((t, o) => t + o.n, 0),
      sac: inventaire, armes: lire(c.armes), armure: lire(c.armure), nourriture: lire(c.nourriture),
      // Emplacements débloqués : 4 armes et 2 accessoires au départ, plus les objets qui en ouvrent.
      placesArmes: Math.min(6, 4 + compte(/^UnlockEquipmentSlot_Weapon_/)),
      placesAccessoires: Math.min(4, 2 + compte(/^UnlockEquipmentSlot_Accessory_/)),
      importants: importants.length,
    };
  }
  w.ItemContainerSaveData = null;
  // Aptitudes au travail de chaque espèce (filtres du Paldex de la page).
  resultat.travaux = TRAVAIL;

  // Guildes et bases.
  const guildeDe = table();
  for (const [, v] of w.GroupSaveDataMap || []) {
    const type = v && v.GroupType;
    if (type !== "EPalGroupType::Guild" && type !== "EPalGroupType::IndependentGuild") continue;
    const g = groupe(v.RawData, type);
    if (!g.id) continue;
    for (const uid of g.membres) guildeDe[uid] = g.id;
    resultat.guildes.push({ id: g.id, nom: texte(g.nom, 40) || "Guilde", niveauBase: g.niveauBase || 0,
      bases: (g.bases || []).length, admin: g.admin || null, membres: g.membres });
  }
  const bases = table();
  for (const [id, v] of w.BaseCampSaveData || []) {
    const b = base(v && v.RawData);
    if (b.erreur) continue;
    bases[b.id || id] = { id: b.id || id, nom: texte(b.nom, 40) || null, position: versCarte(b.position), guilde: b.guilde, objets: 0 };
  }

  // Constructions : objets posés par un joueur, par sorte et par base.
  const sortes = table();
  let construits = 0;
  const mos = Array.isArray(w.MapObjectSaveData) ? w.MapObjectSaveData : null;
  for (const mo of mos || []) {
    const raw = mo && mo.Model && mo.Model.RawData;
    const o = objet(raw);
    if (!o) continue;
    if (bases[o.base]) bases[o.base].objets++;
    if (o.par !== GUID_NUL) {
      construits++;
      const s = texte(mo.MapObjectId, 60) || "?";
      sortes[s] = (sortes[s] || 0) + 1;
    }
  }
  resultat.constructions = { total: construits, sortes: Object.entries(sortes).sort((a, b) => b[1] - a[1]).slice(0, 40).map(([id, n]) => ({ id, n })) };
  resultat.bases = Object.values(bases);

  // Une fiche par joueur : Level.sav (nom, niveau) + son fichier (captures, records…).
  const uids = new Set([...Object.keys(joueurs), ...Object.keys(parUid)]);
  resultat.joueurs = [...uids].map((uid) => {
    const j = joueurs[uid] || { uid, nom: "?", niveau: 1, exp: 0 };
    return { ...j, ...(parUid[uid] || {}), pals: palsParJoueur[uid] || 0, guilde: guildeDe[uid] || null, meilleurs: equipes[uid] || [], fiche: fiches[uid] || null };
  }).sort((a, b) => b.niveau - a.niveau || b.exp - a.exp);
  return resultat;
}
