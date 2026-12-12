// Lecture d'un monde Palworld (serveur dédié) pour la page publique d'un serveur : jour en jeu,
// joueurs (niveau, position, captures, boss, paldeck…), pals, guildes, bases et constructions.
// Lecture seule, rien n'est jamais réécrit.
//
// Formats (vérifiés sur le serveur dédié v1.0.5, build 25247047, le 12/12/2026) :
// - un .sav = en-tête de 12 octets (taille décompressée u32, taille compressée u32, « PlM » ou
//   « PlZ », puis la sorte : 0x31 une compression, 0x32 deux), précédé de 12 octets « CNK » sur
//   certaines versions. PlM = Oodle Kraken (décompressé par ooz, voir plus bas), PlZ = zlib ;
// - dedans, un fichier GVAS d'Unreal Engine 5 : en-tête, puis des propriétés « nom, type, taille,
//   valeur » jusqu'à « None ». Mêmes règles que palworld-save-tools (cheahjs, MIT) : structures
//   connues (Vector en double…), clés de map en Guid par défaut, indices de type par chemin ;
// - RawData des personnages : des propriétés (SaveParameter) ; RawData des guildes et des bases :
//   des champs à la suite, lus comme le fait palworld-save-tools (rawdata/group.py, base_camp.py).
//
// ooz.wasm : décompresseur Kraken libre, tiré du paquet npm ooz-wasm 2.0.0 (SnosMe/ooz-wasm,
// GPL-3.0-or-later, d'après ooz de Powzix), sha256 be3ceea0fc7b4a9ea24715781ea55de9645964a8f2347a1b06c0c859a2eb4bcd.
// Le Worker ne peut pas compiler de WebAssembly à la volée : le module est importé tel quel et
// instancié avec les deux fonctions qu'il attend (agrandir la mémoire, copier dans la mémoire).

import oozWasm from "./ooz.wasm";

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

async function inflate(octets) {
  return new Uint8Array(await new Response(new Response(octets).body.pipeThrough(new DecompressionStream("deflate"))).arrayBuffer());
}

// Le GVAS d'un .sav. PlM : une vue sur la mémoire du décompresseur, valable jusqu'à
// la décompression suivante (pas de copie : Level.sav fait près de 50 Mo une fois ouvert).
export async function ouvrirSav(octets, ooz) {
  let d = 0;
  if (octets[8] === 0x43 && octets[9] === 0x4e && octets[10] === 0x4b) d = 12;   // « CNK »
  const v = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  const brut = v.getUint32(d, true), comp = v.getUint32(d + 4, true);
  const magie = String.fromCharCode(octets[d + 8], octets[d + 9], octets[d + 10]), sorte = octets[d + 11];
  const donnees = octets.subarray(d + 12, d + 12 + comp);
  if (magie === "PlZ") {
    let r = await inflate(donnees);
    if (sorte === 0x32) r = await inflate(r);
    if (r.length !== brut) throw new Error("taille décompressée inattendue");
    return r;
  }
  if (magie !== "PlM") throw new Error("pas une sauvegarde Palworld (" + magie + ")");
  const o = ooz || await decompresseurOoz();
  if (o.dernier) { o.free(o.dernier); o.dernier = 0; }
  const src = o.malloc(donnees.length);
  new Uint8Array(o.memoire.buffer).set(donnees, src);
  const dst = o.malloc(brut + 64);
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
};

const hex8 = (n) => (n >>> 0).toString(16).toUpperCase().padStart(8, "0");
export const GUID_NUL = "00000000000000000000000000000000";

class Lecteur {
  constructor(octets, garder) {
    this.o = octets;
    this.v = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
    this.p = 0;
    this.garder = garder || null;   // chemin → faut-il lire cette propriété (sinon sautée)
  }
  u8() { return this.o[this.p++]; }
  i32() { const x = this.v.getInt32(this.p, true); this.p += 4; return x; }
  u32() { const x = this.v.getUint32(this.p, true); this.p += 4; return x; }
  i64() { const x = this.v.getBigInt64(this.p, true); this.p += 8; return Number(x); }
  u64() { const x = this.v.getBigUint64(this.p, true); this.p += 8; return Number(x); }
  f32() { const x = this.v.getFloat32(this.p, true); this.p += 4; return x; }
  f64() { const x = this.v.getFloat64(this.p, true); this.p += 8; return x; }
  // Guid : quatre u32 en hexadécimal majuscule, comme les noms de fichiers des joueurs.
  guid() { const g = hex8(this.v.getUint32(this.p, true)) + hex8(this.v.getUint32(this.p + 4, true)) + hex8(this.v.getUint32(this.p + 8, true)) + hex8(this.v.getUint32(this.p + 12, true)); this.p += 16; return g; }
  guidOpt() { if (this.u8()) this.p += 16; }
  fstring() {
    const n = this.i32();
    if (n === 0) return "";
    if (n > 0) {
      if (n > 1 << 20) throw new Error("chaîne trop longue");
      let s = "";
      const fin = this.p + n - 1;
      for (let i = this.p; i < fin; i++) s += String.fromCharCode(this.o[i]);
      this.p += n;
      return s;
    }
    const m = -n;
    if (m > 1 << 20) throw new Error("chaîne trop longue");
    let s = "";
    for (let i = 0; i < m - 1; i++) s += String.fromCharCode(this.v.getUint16(this.p + 2 * i, true));
    this.p += 2 * m;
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
    const o = {};
    for (;;) {
      const nom = this.fstring();
      if (nom === "None") return o;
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
      case "Int16Property": this.guidOpt(); { const x = this.v.getInt16(this.p, true); this.p += 2; return x; }
      case "UInt16Property": this.guidOpt(); { const x = this.v.getUint16(this.p, true); this.p += 2; return x; }
      case "Int8Property": this.guidOpt(); { const x = this.v.getInt8(this.p); this.p += 1; return x; }
      case "FloatProperty": this.guidOpt(); return this.f32();
      case "DoubleProperty": this.guidOpt(); return this.f64();
      case "StrProperty": case "NameProperty": this.guidOpt(); return this.fstring();
      case "EnumProperty": { this.fstring(); this.guidOpt(); const d = this.p; const s = this.fstring(); this.p = d + taille; return s; }
      case "ByteProperty": {
        const enumNom = this.fstring();
        this.guidOpt();
        const d = this.p;
        const x = enumNom === "None" && taille === 1 ? this.u8() : this.fstring();
        this.p = d + taille;
        return x;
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
          const n = this.u32(), l = [];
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

  conteneur(taille, chemin, lire) {
    const debut = this.p;
    if (this.garder && !this.garder(chemin)) { this.p = debut + taille; return undefined; }
    let v;
    try { v = lire(); }
    catch (e) { v = undefined; }
    this.p = debut + taille;
    return v;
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
    const n = this.u32();
    if (t === "ByteProperty" && taille === n + 4) {
      const b = this.o.subarray(this.p, this.p + n);
      this.p += n;
      return b;
    }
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
    const n = this.u32(), l = [];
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

// Fichier GVAS complet : ses propriétés (garder : quelles propriétés-conteneurs lire).
export function lireGvas(octets, garder) {
  const l = new Lecteur(octets, garder);
  l.entete();
  return l.proprietes("");
}

// Liste de paires [clé, valeur] d'une map → objet (clés en chaînes).
const objetDe = (paires) => Object.fromEntries((paires || []).map(([k, v]) => [String(k), v]));

// ------------------------------------------------------------------ données brutes (RawData)

function personnage(raw) {
  try { return new Lecteur(raw).proprietes(".worldSaveData.CharacterSaveParameterMap.Value.RawData").SaveParameter || null; }
  catch (e) { return null; }
}

// Guildes (d'après rawdata/group.py, revu pour Palworld 1.0) : nom, membres et bases.
// Les membres se lisent dans la liste des personnages du groupe (UID du joueur non nul) : c'est
// la seule partie dont la forme n'a pas changé entre les versions du jeu.
function groupe(raw, type) {
  const r = new Lecteur(raw), g = { membres: [] };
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
  const r = new Lecteur(raw), b = {};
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
  if (!raw || raw.length < 216) return null;
  const r = new Lecteur(raw);
  r.p = 32;
  const baseId = r.guid();
  r.p = 64 + 8 + 80 + 48;
  return { base: baseId, par: r.guid() };
}

// ------------------------------------------------------------------ positions et temps

// Coordonnées du monde → celles de la carte du jeu (Palworld 1.0 : même formule que les outils
// de carte de la communauté, x et y de l'écran du jeu).
export function versCarte(p) {
  if (!p) return null;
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

// Tout ce que la page montre d'un monde Palworld. lire(chemin) rend les octets d'un fichier du
// monde (« Level.sav », « Players/<UID>.sav »…) ou null.
export async function lireMondePalworld(lire, fichiers) {
  const ooz = await decompresseurOoz();
  const resultat = { joueurs: [], guildes: [], bases: [], pals: {}, constructions: {} };

  // Joueurs d'abord (petits fichiers) : le décompresseur ne garde que le dernier fichier ouvert.
  const parUid = {};
  for (const chemin of Object.keys(fichiers || {}).sort()) {
    const m = /^Players\/([0-9A-F]{32})\.sav$/i.exec(chemin);
    if (!m) continue;
    const brut = await lire(chemin);
    if (!brut) continue;
    try {
      const sd = (lireGvas(await ouvrirSav(brut, ooz)).SaveData) || {};
      const rec = sd.RecordData || {};
      const t = sd.LastTransform && sd.LastTransform.Translation;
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
      const sd = (lireGvas(await ouvrirSav(meta, ooz)).SaveData) || {};
      resultat.nomMonde = texte(sd.WorldName, 60);
    } catch (e) { /* sans nom */ }
  }

  const level = await lire("Level.sav");
  if (!level) return resultat;
  const garder = (chemin) => {
    const m = /^\.worldSaveData\.([^.]+)/.exec(chemin);
    if (!m) return true;
    return ["CharacterSaveParameterMap", "GroupSaveDataMap", "BaseCampSaveData", "GameTimeSaveData", "MapObjectSaveData"].includes(m[1])
      && !/^\.worldSaveData\.MapObjectSaveData\.MapObjectSaveData\.(ConcreteModel|ModelMap|EffectMap)/.test(chemin)
      && !/\.Model\.(EffectMap|BuildProcess|Connector)/.test(chemin);
  };
  const w = (lireGvas(await ouvrirSav(level, ooz), garder).worldSaveData) || {};

  const gt = w.GameTimeSaveData || {};
  resultat.jour = Math.floor(nombre(gt.GameDateTimeTicks) / 1e7 / 86400);
  resultat.heuresServeur = Math.round(nombre(gt.RealDateTimeTicks) / 1e7 / 3600);

  // Personnages : joueurs et pals.
  const joueurs = {}, especes = {}, palsParJoueur = {}, meilleurs = [];
  let total = 0, rares = 0, sansProprio = 0;
  for (const [cle, valeur] of w.CharacterSaveParameterMap || []) {
    const sp = personnage(valeur && valeur.RawData);
    if (!sp) continue;
    if (sp.IsPlayer) {
      const uid = String(cle.PlayerUId || "");
      joueurs[uid] = { uid, nom: texte(sp.NickName, 40) || "?", niveau: niveauDe(sp), exp: nombre(sp.Exp) };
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
    meilleurs.push({ espece, alpha, niveau: niv, nom: texte(sp.NickName, 30), rare: !!sp.IsRarePal, proprio, rang: nombre(sp.Rank) });
  }
  // Les meilleurs pals de chacun (niveau, puis rang de fusion) : le premier lui sert d'avatar.
  const tri = (a, b) => b.niveau - a.niveau || b.rang - a.rang || a.alpha - b.alpha;
  const equipes = {};
  for (const p of meilleurs) if (p.proprio) (equipes[p.proprio] || (equipes[p.proprio] = [])).push(p);
  for (const uid of Object.keys(equipes)) equipes[uid] = equipes[uid].sort(tri).slice(0, 8);
  resultat.pals = {
    total, rares, sauvages: sansProprio,
    especes: Object.values(especes).sort((a, b) => b.n - a.n),
    meilleurs: meilleurs.slice().sort(tri).slice(0, 12),
  };

  // Guildes et bases.
  const guildeDe = {};
  for (const [, v] of w.GroupSaveDataMap || []) {
    const type = v && v.GroupType;
    if (type !== "EPalGroupType::Guild" && type !== "EPalGroupType::IndependentGuild") continue;
    const g = groupe(v.RawData, type);
    if (!g.id) continue;
    for (const uid of g.membres) guildeDe[uid] = g.id;
    resultat.guildes.push({ id: g.id, nom: texte(g.nom, 40) || "Guilde", niveauBase: g.niveauBase || 0,
      bases: (g.bases || []).length, admin: g.admin || null, membres: g.membres });
  }
  const bases = {};
  for (const [id, v] of w.BaseCampSaveData || []) {
    const b = base(v && v.RawData);
    if (b.erreur) continue;
    bases[b.id || id] = { id: b.id || id, nom: texte(b.nom, 40) || null, position: versCarte(b.position), guilde: b.guilde, objets: 0 };
  }

  // Constructions : objets posés par un joueur, par sorte et par base.
  const sortes = {};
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
    return { ...j, ...(parUid[uid] || {}), pals: palsParJoueur[uid] || 0, guilde: guildeDe[uid] || null, meilleurs: equipes[uid] || [] };
  }).sort((a, b) => b.niveau - a.niveau || b.exp - a.exp);
  return resultat;
}
