// Une partie Palworld en coop devient le monde d'un serveur dédié : l'hôte y garde son personnage,
// ses pals, sa guilde et ses constructions.
//
// Dans une partie en coop, l'hôte est le joueur 00000000000000000000000000000001. Un serveur dédié
// donne à chaque joueur Steam un identifiant calculé de son compte (uidSteam) : sans conversion, il ne
// reconnaît pas l'hôte et lui fait recréer un personnage. On remplace donc l'ancien identifiant par le
// nouveau partout où le jeu l'écrit, et seulement là.
//
// Tout se fait sur une copie, sur place : un identifiant fait toujours 16 octets, aucune taille ne
// change et le reste du fichier est repris octet pour octet, même ce que ce code ne connaît pas (une
// version plus récente du jeu ajoute des champs). Dans le doute (forme inconnue, personnage de l'hôte
// introuvable), on lève une erreur : pas de monde à moitié converti.
//
// Ce module tourne dans la vue de l'appli (il voyage dans l'exe, voir ConversionCoop dans Palworld.cs)
// et dans Node pour le banc (tests/banc-coop.mjs). Formats vérifiés le 21/12/2026 sur trois parties en
// coop et sur le même monde avant et après son passage sur un serveur dédié. Le décompresseur est le
// ooz.wasm du Worker (GPL-3.0, voir worker/palworld.js) ; on réécrit en « PlZ » (zlib), que le jeu
// relit toujours et remplace par son propre format à sa première sauvegarde.

export const UID_HOTE = "00000000000000000000000000000001";

// ------------------------------------------------------------------ identifiants

// Guid du jeu (quatre u32 en hexadécimal, comme les noms des fichiers des joueurs) → 16 octets.
export function octetsUid(hex) {
  if (!/^[0-9A-F]{32}$/i.test(hex)) throw new Error("identifiant de joueur invalide");
  const o = new Uint8Array(16), v = new DataView(o.buffer);
  for (let i = 0; i < 4; i++) v.setUint32(4 * i, parseInt(hex.slice(8 * i, 8 * i + 8), 16), true);
  return o;
}

// Identifiant d'un joueur Steam sur un serveur dédié : CityHash64 du SteamID64 écrit en UTF-16
// (34 octets, donc la branche « 33 à 64 octets » de CityHash), replié sur 32 bits comme le fait Unreal.
export function uidSteam(steamId) {
  if (!/^7656119\d{10}$/.test(steamId)) throw new Error("compte Steam invalide");
  const o = new Uint8Array(34), v = new DataView(o.buffer);
  for (let i = 0; i < 17; i++) v.setUint16(2 * i, steamId.charCodeAt(i), true);
  const u = (x) => BigInt.asUintN(64, x), lire = (p) => v.getBigUint64(p, true);
  const tourne = (x, n) => u((x >> n) | (x << (64n - n)));
  const inverse = (x) => { const t = new DataView(new ArrayBuffer(8)); t.setBigUint64(0, x, true); return t.getBigUint64(0, false); };
  const n = o.length, k2 = 0x9ae16a3b2f90404fn, m = u(k2 + 2n * BigInt(n));
  let a = u(lire(0) * k2), b = lire(8);
  const c = lire(n - 24), d = lire(n - 32), e = u(lire(16) * k2), f = u(lire(24) * 9n), g = lire(n - 8), h = u(lire(n - 16) * m);
  const p = u(tourne(u(a + g), 43n) + u(tourne(b, 30n) + c) * 9n);
  const q = u((u(a + g) ^ d) + f + 1n);
  const w = u(inverse(u(u(p + q) * m)) + h);
  const x = u(tourne(u(e + f), 42n) + c);
  const y = u(u(inverse(u(u(q + w) * m)) + g) * m);
  const z = u(e + f + c);
  a = u(inverse(u(u(x + z) * m + y)) + b);
  b = u(u(z + a) * m + d + h);
  b = u((b ^ (b >> 47n)) * m);
  const hache = u(b + x);
  const court = BigInt.asUintN(32, (hache & 0xffffffffn) + (hache >> 32n) * 23n);
  return court.toString(16).toUpperCase().padStart(8, "0") + "0".repeat(24);
}

// ------------------------------------------------------------------ fichiers .sav

const TAILLE_MAX = 1024 * 1024 * 1024;

async function decompresseur(moduleOoz) {
  let memoire = null;
  const instance = await WebAssembly.instantiate(moduleOoz, {
    a: {
      a: (taille) => {
        taille >>>= 0;
        const avant = memoire.buffer.byteLength;
        if (taille <= avant) return 1;
        if (taille > 0x7fff0000) return 0;
        try { memoire.grow(Math.ceil((taille - avant) / 65536)); return 1; } catch (e) { return 0; }
      },
      b: (dest, src, n) => { new Uint8Array(memoire.buffer).copyWithin(dest, src, src + n); },
    },
  });
  const x = instance.exports;
  memoire = x.c;
  x.d();
  return { memoire, malloc: x.e, kraken: x.g };
}

const flux = async (octets, f) => new Uint8Array(await new Response(new Response(octets).body.pipeThrough(f)).arrayBuffer());

// Le contenu d'un .sav, dans une mémoire à lui (on le modifie sur place).
export async function ouvrir(octets, moduleOoz) {
  const d = octets[8] === 0x43 && octets[9] === 0x4e && octets[10] === 0x4b ? 12 : 0;   // « CNK »
  if (octets.length < d + 12) throw new Error("fichier trop court");
  const v = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  const brut = v.getUint32(d, true), comp = v.getUint32(d + 4, true);
  const magie = String.fromCharCode(octets[d + 8], octets[d + 9], octets[d + 10]), sorte = octets[d + 11];
  if (brut > TAILLE_MAX) throw new Error("sauvegarde trop grosse");
  let r;
  if (magie === "PlZ") {
    r = await flux(sorte === 0x32 ? octets.subarray(d + 12) : octets.subarray(d + 12, d + 12 + comp), new DecompressionStream("deflate"));
    if (sorte === 0x32) r = await flux(r, new DecompressionStream("deflate"));
  } else if (magie === "PlM") {
    // Un décompresseur par fichier : sa mémoire part avec lui.
    const o = await decompresseur(moduleOoz);
    const src = o.malloc(comp), dst = o.malloc(brut + 64);
    if (!src || !dst) throw new Error("mémoire insuffisante");
    new Uint8Array(o.memoire.buffer).set(octets.subarray(d + 12, d + 12 + comp), src);
    if (o.kraken(src, comp, dst, brut) !== brut) throw new Error("décompression ratée");
    r = new Uint8Array(o.memoire.buffer, dst, brut).slice();
  } else throw new Error("pas une sauvegarde Palworld");
  if (r.length !== brut) throw new Error("taille décompressée inattendue");
  return r;
}

export async function fermer(contenu) {
  const z = await flux(contenu, new CompressionStream("deflate"));
  const r = new Uint8Array(12 + z.length), v = new DataView(r.buffer);
  v.setUint32(0, contenu.length, true);
  v.setUint32(4, z.length, true);
  r.set([0x50, 0x6c, 0x5a, 0x31], 8);   // « PlZ1 »
  r.set(z, 12);
  return r;
}

// ------------------------------------------------------------------ parcours d'un fichier GVAS

// Tailles des structures natives d'Unreal, écrites sans propriétés.
const NATIVES = { Vector: 24, Rotator: 24, Quat: 32, Vector2D: 16, LinearColor: 16, Color: 4, DateTime: 8, Timespan: 8, IntPoint: 8, IntVector: 12, Guid: 16 };
const LATIN = new TextDecoder("latin1"), UTF16 = new TextDecoder("utf-16le");

// Passe sur les propriétés et signale chaque Guid et chaque suite d'octets (RawData) avec son chemin.
// `voulu` dit dans quels conteneurs entrer ; les autres sont sautés d'après leur taille. `guids` : les
// clés de map et éléments d'ensemble qui sont des Guid nus et non des propriétés.
class Parcours {
  constructor(o, debut, fin) {
    this.o = o;
    this.v = new DataView(o.buffer, o.byteOffset, o.byteLength);
    this.p = debut || 0;
    this.fin = fin === undefined ? o.length : fin;
  }
  avance(n) { const p = this.p; if (n < 0 || p + n > this.fin) throw new RangeError("fin des données"); this.p = p + n; return p; }
  u8() { return this.o[this.avance(1)]; }
  i32() { return this.v.getInt32(this.avance(4), true); }
  u32() { return this.v.getUint32(this.avance(4), true); }
  u64() { return Number(this.v.getBigUint64(this.avance(8), true)); }
  texte() {
    const n = this.i32();
    if (n === 0) return "";
    if (n > 0) { const p = this.avance(n); return LATIN.decode(this.o.subarray(p, p + n - 1)); }
    const p = this.avance(-2 * n);
    return UTF16.decode(this.o.subarray(p, p - 2 * n - 2));
  }
  // Guid facultatif écrit après le type d'une propriété.
  guidEnTete() { if (this.u8()) this.avance(16); }

  fichier(vu) {
    if (this.u32() !== 0x53415647) throw new Error("pas un fichier GVAS");
    const version = this.u32();
    this.avance(version >= 3 ? 8 : 4);
    this.avance(10);
    this.texte();
    this.i32();
    this.avance(20 * this.u32());
    this.texte();
    this.proprietes("", vu);
  }

  proprietes(chemin, vu) {
    for (;;) {
      const nom = this.texte();
      if (nom === "None") return;
      const type = this.texte(), taille = this.u64();
      this.propriete(type, taille, chemin + "." + nom, vu);
    }
  }

  propriete(type, taille, chemin, vu) {
    if (type === "BoolProperty") {
      const oui = this.u8() !== 0;
      this.guidEnTete();
      if (vu.valeur) vu.valeur(chemin, oui);
      return;
    }
    let st = null, st2 = null;
    if (type === "EnumProperty" || type === "ByteProperty" || type === "ArrayProperty" || type === "SetProperty") st = this.texte();
    else if (type === "StructProperty") { st = this.texte(); this.avance(16); }
    else if (type === "MapProperty") { st = this.texte(); st2 = this.texte(); }
    this.guidEnTete();
    const debut = this.avance(taille), fin = this.p;
    const conteneur = type === "ArrayProperty" || type === "SetProperty" || type === "MapProperty";
    if (!conteneur && type !== "StructProperty") {
      if (vu.valeur) { this.p = debut; vu.valeur(chemin, this.scalaire(type)); this.p = fin; }
      return;
    }
    if (vu.voulu && !vu.voulu(chemin)) return;
    this.p = debut;
    if (type === "StructProperty") this.structure(st, chemin, vu);
    else if (type === "ArrayProperty") this.tableau(st, chemin, vu);
    else {
      this.u32();   // éléments retirés
      const n = this.u32();
      for (let i = 0; i < n; i++) {
        this.element(st, chemin + (st2 ? ".Key" : ""), vu);
        if (st2) this.element(st2, chemin + ".Value", vu);
      }
    }
    if (this.p !== fin) throw new Error("forme inconnue : " + chemin);
  }

  // Valeur simple : texte, nombre, ou undefined pour les types dont on ne se sert pas.
  scalaire(type) {
    if (type === "NameProperty" || type === "EnumProperty" || type === "StrProperty") return this.texte();
    if (type === "IntProperty") return this.i32();
    if (type === "FloatProperty") return this.v.getFloat32(this.avance(4), true);
    return undefined;
  }

  structure(st, chemin, vu) {
    const n = NATIVES[st];
    if (n === undefined) { this.proprietes(chemin, vu); return; }
    const p = this.avance(n);
    if (st === "Guid") vu.guid(chemin, p);
  }

  tableau(t, chemin, vu) {
    const n = this.u32();
    if (t === "ByteProperty") { const p = this.avance(n); if (vu.brut) vu.brut(chemin, p, p + n); return; }
    if (t !== "StructProperty") { for (let i = 0; i < n; i++) this.element(t, chemin, vu); return; }
    this.texte(); this.texte(); this.u64();
    const st = this.texte();
    this.avance(17);
    for (let i = 0; i < n; i++) this.structure(st, chemin, vu);
  }

  element(t, chemin, vu) {
    switch (t) {
      case "StructProperty":
        if (vu.guids && vu.guids.has(chemin)) vu.guid(chemin, this.avance(16));
        else this.proprietes(chemin, vu);
        return;
      case "EnumProperty": case "NameProperty": case "StrProperty": this.texte(); return;
      case "BoolProperty": case "ByteProperty": this.avance(1); return;
      case "IntProperty": case "UInt32Property": case "FloatProperty": this.avance(4); return;
      case "Int64Property": case "UInt64Property": case "DoubleProperty": this.avance(8); return;
      default: throw new Error("type inconnu : " + t);
    }
  }
}

// ------------------------------------------------------------------ la conversion

const egal = (o, p, motif) => { for (let i = 0; i < 16; i++) if (o[p + i] !== motif[i]) return false; return true; };
const cle = (o, p) => { let s = ""; for (let i = 0; i < 16; i++) s += String.fromCharCode(o[p + i]); return s; };

// Le même Guid écrit partout où le fichier le porte dans un champ connu.
class Remplaceur {
  constructor(o, ancien, nouveau) { this.o = o; this.ancien = ancien; this.nouveau = nouveau; this.comptes = {}; }
  est(p) { return egal(this.o, p, this.ancien); }
  si(p, quoi) {
    if (!this.est(p)) return false;
    this.o.set(this.nouveau, p);
    this.comptes[quoi] = (this.comptes[quoi] || 0) + 1;
    return true;
  }
}

// Guilde (GroupSaveDataMap.RawData) : après les poignées des personnages, les bases, le nom, les repères
// de la carte, le chef et les membres. Forme de Palworld 1.0, lue jusqu'au dernier membre.
function guilde(r, debut, fin) {
  const l = new Parcours(r.o, debut, fin);
  l.avance(16);
  l.texte();
  l.avance(32 * l.u32());   // poignées { joueur, personnage } : traitées avec les paires
  l.u8(); l.u32();
  l.avance(16 * l.u32());   // bases
  l.u32(); l.u32();
  l.avance(16 * l.u32());   // points des bases
  l.texte();
  r.si(l.avance(16), "guilde");                                          // dernier à l'avoir renommée
  for (let n = l.u32(); n > 0; n--) { l.avance(44); r.si(l.avance(16), "guilde"); }   // repères
  l.avance(l.u32() + 4);
  const chef = l.avance(16);
  r.si(chef, "guilde");
  let chefMembre = false;
  const membres = l.u32();
  for (let n = membres; n > 0; n--) {
    const uid = l.avance(16);
    r.si(uid, "guilde");
    if (egal(r.o, uid, r.o.subarray(chef, chef + 16))) chefMembre = true;
    l.avance(8);
    l.texte();
    l.u8();
  }
  if (membres && !chefMembre) throw new Error("guilde illisible");
}

// Level.sav. `personnage` : l'InstanceId du personnage de l'hôte (16 octets), lu dans son fichier.
export function convertirNiveau(o, ancien, nouveau, personnage) {
  const r = new Remplaceur(o, ancien, nouveau);
  const instanceHote = cle(personnage, 0);
  const VOULUS = /^\.worldSaveData(\.(CharacterSaveParameterMap|GroupSaveDataMap|MapObjectSaveData|InLockerCharacterInstanceIDArray)(\..*)?)?$/;
  const palsHote = new Set();
  let cleJoueur = 0, sorteGroupe = "", objet = "", hote = 0;

  // Un pal que la partie range sous l'identifiant de l'hôte passe sous le Guid nul, comme tous les
  // autres pals. Sa clé, sa place et sa poignée de guilde changent ensemble (paires, plus bas).
  const zero = new Uint8Array(16);

  new Parcours(o).fichier({
    voulu: (c) => VOULUS.test(c),
    guids: new Set([".worldSaveData.GroupSaveDataMap.Key"]),
    valeur: (c, x) => {
      if (c === ".worldSaveData.GroupSaveDataMap.Value.GroupType") sorteGroupe = x;
      else if (c === ".worldSaveData.MapObjectSaveData.MapObjectId") objet = x.toLowerCase();
    },
    guid: (c, p) => {
      if (c === ".worldSaveData.CharacterSaveParameterMap.Key.PlayerUId") cleJoueur = p;
      else if (c === ".worldSaveData.CharacterSaveParameterMap.Key.InstanceId") {
        if (!r.est(cleJoueur)) return;
        const instance = cle(o, p);
        if (instance === instanceHote) { hote++; r.si(cleJoueur, "personnage"); }
        else { palsHote.add(instance); o.set(zero, cleJoueur); }
      } else if (c.startsWith(".worldSaveData.InLockerCharacterInstanceIDArray") && c.endsWith("PlayerUId")) r.si(p, "coffre dimensionnel");
    },
    brut: (c, debut, fin) => {
      switch (c) {
        case ".worldSaveData.CharacterSaveParameterMap.Value.RawData":
          new Parcours(o, debut, fin).proprietes("", { guid: (champ, p) => r.si(p, champ.split(".").pop()) });
          break;
        case ".worldSaveData.GroupSaveDataMap.Value.RawData":
          if (sorteGroupe === "EPalGroupType::Guild" || sorteGroupe === "EPalGroupType::IndependentGuild") guilde(r, debut, fin);
          break;
        case ".worldSaveData.MapObjectSaveData.Model.RawData":
          // Celui qui l'a construit : 200 octets après le début, comme `objet` dans worker/palworld.js.
          if (fin - debut < 216) throw new Error("forme inconnue : constructions");
          r.si(debut + 200, "constructions");
          break;
        case ".worldSaveData.MapObjectSaveData.ConcreteModel.RawData":
          if (/sign/.test(objet)) panneau(r, debut, fin);
          else if (/death/.test(objet)) for (let p = debut + 32; p + 16 <= fin; p += 4) r.si(p, "affaires tombées");
          break;
        case ".worldSaveData.MapObjectSaveData.ConcreteModel.ModuleMap.Value.RawData":
          serrure(r, debut, fin);
          break;
      }
    },
  });
  if (hote !== 1) throw new Error("personnage de l'hôte introuvable dans le monde");
  paires(r, personnage, palsHote, zero);
  return { ...r.comptes, palsRanges: palsHote.size };
}

// Panneau : son texte, puis celui qui l'a écrit. Un panneau d'une autre forme est laissé tel quel.
function panneau(r, debut, fin) {
  try {
    const l = new Parcours(r.o, debut + 36, fin);
    l.texte();
    r.si(l.avance(16), "panneaux");
  } catch (e) { if (!(e instanceof RangeError)) throw e; }
}

// Serrure à code : état, code, puis ceux qui l'ont essayé (identifiant, essais ratés, réussite). Les
// autres modules n'ont pas cette forme : on ne touche qu'à une liste qui va juste au bout.
function serrure(r, debut, fin) {
  if (fin - debut < 33) return;
  try {
    const l = new Parcours(r.o, debut, fin);
    if (l.u8() > 4) return;
    l.texte();
    const n = l.u32();
    if (!n || l.p + 24 * n !== fin) return;
    for (let i = 0; i < n; i++) { r.si(l.avance(16), "serrures"); l.avance(8); }
  } catch (e) { if (!(e instanceof RangeError)) throw e; }
}

// Ailleurs (places des équipes et des boîtes, poignées des guildes, travaux des bases), un personnage
// est désigné par la paire { joueur, personnage } : 32 octets, donc jamais trouvés par hasard.
function paires(r, personnage, palsHote, zero) {
  const o = r.o, hote = cle(personnage, 0), fin = o.length - 32;
  let nuls = 0;
  for (let i = 0; i <= o.length - 20; i++) {
    if (o[i] === 0) { nuls++; continue; }
    // UID_HOTE en mémoire : douze octets nuls, puis 1, 0, 0, 0.
    if (nuls >= 12 && o[i] === 1 && o[i + 1] === 0 && o[i + 2] === 0 && o[i + 3] === 0 && i - 12 <= fin) {
      const instance = cle(o, i + 4);
      if (instance === hote) { r.si(i - 12, "paires"); }
      else if (palsHote.has(instance)) o.set(zero, i - 12);
    }
    nuls = 0;
  }
}

// Fichier d'un joueur (Players\<uid>.sav) : son identifiant, deux fois.
export function convertirJoueur(o, ancien, nouveau) {
  const r = new Remplaceur(o, ancien, nouveau);
  let personnage = null;
  new Parcours(o).fichier({
    voulu: (c) => c === ".SaveData" || c === ".SaveData.IndividualId" || c === ".SaveData.PlayerUId" || c.startsWith(".SaveData.IndividualId."),
    guid: (c, p) => {
      if (c === ".SaveData.PlayerUId" || c === ".SaveData.IndividualId.PlayerUId") r.si(p, "joueur");
      else if (c === ".SaveData.IndividualId.InstanceId") personnage = o.slice(p, p + 16);
    },
  });
  if (r.comptes.joueur !== 2 || !personnage) throw new Error("fichier de l'hôte illisible");
  return personnage;
}

// Coffre dimensionnel (_dps.sav) : des pals entiers, avec leurs dresseurs. Rend le nombre de champs changés.
export function convertirCoffre(o, ancien, nouveau) {
  const r = new Remplaceur(o, ancien, nouveau);
  new Parcours(o).fichier({ guid: (c, p) => r.si(p, "coffre") });
  return r.comptes.coffre || 0;
}

// Réglages choisis à la création de la partie (WorldOption.sav), que le serveur dédié lit dans
// PalWorldSettings.ini : { nom : valeur telle qu'écrite dans le .ini }. Seulement ceux du jeu : ni ceux
// du réseau, que l'appli fixe, ni bAutoResetGuildNoOnlinePlayers, vrai en coop et qui effacerait la
// guilde et ses bases quand personne ne joue pendant trois jours.
const REGLAGES = new Set(("RandomizerType RandomizerSeed bIsRandomizerPalLevelRandom DayTimeSpeedRate NightTimeSpeedRate ExpRate "
  + "PalCaptureRate PalSpawnNumRate PalDamageRateAttack PalDamageRateDefense PlayerDamageRateAttack PlayerDamageRateDefense "
  + "PlayerStomachDecreaceRate PlayerStaminaDecreaceRate PlayerAutoHPRegeneRate PlayerAutoHpRegeneRateInSleep "
  + "PalStomachDecreaceRate PalStaminaDecreaceRate PalAutoHPRegeneRate PalAutoHpRegeneRateInSleep BuildObjectHpRate "
  + "BuildObjectDamageRate BuildObjectDeteriorationDamageRate CollectionDropRate CollectionObjectHpRate "
  + "CollectionObjectRespawnSpeedRate EnemyDropItemRate DeathPenalty bEnablePlayerToPlayerDamage bEnableFriendlyFire "
  + "bEnableInvaderEnemy BaseCampWorkerMaxNum GuildPlayerMaxNum BaseCampMaxNumInGuild PalEggDefaultHatchingTime WorkSpeedRate "
  + "bIsPvP bHardcore bPalLost bCharacterRecreateInHardcore bEnableNonLoginPenalty bEnableFastTravel "
  + "bEnableFastTravelOnlyBaseCamp bIsStartLocationSelectByMap ItemWeightRate SupplyDropSpan EnablePredatorBossPal "
  + "bAllowGlobalPalboxExport bAllowGlobalPalboxImport EquipmentDurabilityDamageRate ItemCorruptionMultiplier "
  + "MonsterFarmActionSpeedRate FishingDifficultyRate bAllowEnhanceStat_Health bAllowEnhanceStat_Attack "
  + "bAllowEnhanceStat_Stamina bAllowEnhanceStat_Weight bAllowEnhanceStat_WorkSpeed").split(" "));
export function lireReglages(o) {
  const r = {};
  new Parcours(o).fichier({
    guid: () => {},
    valeur: (c, x) => {
      const nom = c.replace(/^\.OptionWorldData\.Settings\./, "");
      if (!REGLAGES.has(nom) || x === undefined) return;
      if (typeof x === "boolean") r[nom] = x ? "True" : "False";
      else if (typeof x === "number") r[nom] = Number.isInteger(x) ? String(x) : x.toFixed(6);
      else if (nom === "RandomizerSeed") r[nom] = '"' + x.replace(/["\r\n]/g, "") + '"';
      else if (/^\w+::\w+$/.test(x)) r[nom] = x.split("::")[1];
    },
  });
  return r;
}

// Le monde entier. `fichiers` : chemins relatifs avec des « / » ; `lire(chemin)` rend des octets.
// Rend les fichiers à écrire, une fois que tout est converti et relu ; ceux de l'hôte sous son ancien
// identifiant sont à retirer (`retires`).
export async function convertir({ fichiers, lire, steamId, moduleOoz }) {
  const uid = uidSteam(steamId), ancien = octetsUid(UID_HOTE), nouveau = octetsUid(uid);
  const J = "Players/", hote = J + UID_HOTE + ".sav", coffreHote = J + UID_HOTE + "_dps.sav";
  if (!fichiers.includes(hote)) throw new Error("ce monde ne vient pas d'une partie en coop");
  if (fichiers.some((f) => f.toUpperCase().startsWith((J + uid).toUpperCase())))
    throw new Error("ton compte Steam a déjà un personnage dans ce monde");
  const sorties = new Map();

  const joueur = await ouvrir(await lire(hote), moduleOoz);
  const personnage = convertirJoueur(joueur, ancien, nouveau);
  sorties.set(J + uid + ".sav", await fermer(joueur));

  let niveau = await ouvrir(await lire("Level.sav"), moduleOoz);
  const bilan = convertirNiveau(niveau, ancien, nouveau, personnage);
  const ferme = await fermer(niveau);
  const relu = await ouvrir(ferme, moduleOoz);
  if (relu.length !== niveau.length || relu.some((x, i) => x !== niveau[i])) throw new Error("monde relu différent");
  niveau = null;
  sorties.set("Level.sav", ferme);

  const reglages = fichiers.includes("WorldOption.sav") ? lireReglages(await ouvrir(await lire("WorldOption.sav"), moduleOoz)) : {};

  for (const f of fichiers.filter((x) => /^Players\/[0-9A-F]{32}_dps\.sav$/i.test(x))) {
    const source = await lire(f), coffre = await ouvrir(source, moduleOoz);
    const changes = convertirCoffre(coffre, ancien, nouveau);
    if (changes) bilan.coffres = (bilan.coffres || 0) + changes;
    if (f === coffreHote) sorties.set(J + uid + "_dps.sav", changes ? await fermer(coffre) : source);
    else if (changes) sorties.set(f, await fermer(coffre));
  }

  return { uid, bilan, reglages, sorties, retires: [hote, coffreHote].filter((f) => fichiers.includes(f)) };
}

// Dans un Worker de la vue de l'appli. C'est la page qui lit les fichiers (`demande`, puis `octets`) :
// ce Worker vient d'un blob et n'a pas à atteindre le dossier virtuel. Chaque fichier converti repart en
// base64 par morceaux (le pont avec le C# ne passe que du texte).
export function servir() {
  let recu;
  const lire = (f) => new Promise((ok, non) => {
    recu = (d) => (d.octets ? ok(new Uint8Array(d.octets)) : non(new Error("fichier illisible : " + f)));
    self.postMessage({ demande: f });
  });
  self.onmessage = async (m) => {
    if (!m.data.steamId) { recu(m.data); return; }
    const { fichiers, steamId } = m.data;
    try {
      const moduleOoz = await WebAssembly.compile(await lire("ooz.wasm"));
      const r = await convertir({ fichiers, lire: (f) => lire("monde/" + f), steamId, moduleOoz });
      const MORCEAU = 3 * 256 * 1024;
      for (const [chemin, octets] of r.sorties)
        for (let p = 0; p < octets.length; p += MORCEAU) {
          const bout = octets.subarray(p, p + MORCEAU);
          let t = "";
          for (let i = 0; i < bout.length; i += 8192) t += String.fromCharCode.apply(null, bout.subarray(i, i + 8192));
          self.postMessage({ chemin, debut: p, donnees: btoa(t) });
        }
      self.postMessage({ fini: true, uid: r.uid, bilan: r.bilan, reglages: r.reglages, retires: r.retires });
    } catch (e) {
      const texte = String((e && e.message) || e);
      const ancienne = e instanceof RangeError || /^(forme|type) inconnu/.test(texte);
      self.postMessage({ erreur: ancienne
        ? "Cloudex ne sait pas lire cette partie. Ouvre-la une fois dans Palworld à jour, puis réessaie (" + texte + ")"
        : texte });
    }
  };
}
