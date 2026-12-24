// Banc des sauvegardes Palworld abîmées ou fabriquées (palworld.js). Chaque cas tourne dans son propre
// processus, arrêté au bout de 30 s : une boucle sans fin ou une mémoire qui déborde compte comme un échec.
// Usage : node --import <wasm-loader.mjs> banc-sav.mjs <dépôt> [<dossier d'un vrai monde Palworld>]
import { spawnSync } from "node:child_process";
import { createDeflate, deflateSync } from "node:zlib";
import { once } from "node:events";
import { readFileSync, readdirSync } from "node:fs";
import { join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const [, , depot, troisieme, quatrieme] = process.argv;
const MO = 1 << 20;

// ---------------------------------------------------------------- fabrication de fichiers
const u8 = (n) => Buffer.from([n]);
const u32 = (n) => { const b = Buffer.alloc(4); b.writeUInt32LE(n >>> 0); return b; };
const u64 = (n) => { const b = Buffer.alloc(8); b.writeBigUInt64LE(BigInt(n)); return b; };
const fstr = (s) => Buffer.concat([u32(s.length + 1), Buffer.from(s, "latin1"), u8(0)]);
const AUCUNE = fstr("None");
const prop = (nom, type, taille, suite) => Buffer.concat([fstr(nom), fstr(type), u64(taille), suite]);
const enumeration = (nom, type, valeur) => { const c = fstr(valeur); return prop(nom, "EnumProperty", c.length, Buffer.concat([fstr(type), u8(0), c])); };
const structure = (nom, type, contenu) => prop(nom, "StructProperty", contenu.length, Buffer.concat([fstr(type), Buffer.alloc(16), u8(0), contenu]));
const map = (nom, entrees) => { const c = Buffer.concat([u32(0), u32(entrees.length), ...entrees]);
  return prop(nom, "MapProperty", c.length, Buffer.concat([fstr("StructProperty"), fstr("StructProperty"), u8(0), c])); };
const tableau = (nom, type, taille, contenu) => prop(nom, "ArrayProperty", taille, Buffer.concat([fstr(type), u8(0), contenu]));
const gvas = (proprietes) => Buffer.concat([u32(0x53415647), u32(3), u32(0), u32(0), Buffer.alloc(10), fstr("x"), u32(0), u32(0), fstr("x"), proprietes, AUCUNE]);
// Un .sav : taille ouverte, taille compressée, « PlZ » ou « PlM », sorte, données.
const sav = (annonce, magie, donnees) => new Uint8Array(Buffer.concat([u32(annonce), u32(donnees.length), Buffer.from(magie, "latin1"), u8(0x31), donnees]));
// Un .sav « PlZ » de sorte 0x32 (anciennes versions du jeu) : zlib deux fois, et la taille
// « compressée » de l'en-tête est celle d'après la première décompression.
const savAncien = (contenu) => { const une = deflateSync(contenu);
  return new Uint8Array(Buffer.concat([u32(contenu.length), u32(une.length), Buffer.from("PlZ", "latin1"), u8(0x32), deflateSync(une)])); };
// 200 Ko d'octets au hasard, toujours les mêmes : rien à gagner à les compresser, donc le fichier
// compressé deux fois est plus long que sa taille « compressée » annoncée.
const hasard = () => { const b = Buffer.alloc(200 * 1024); let x = 34;
  for (let i = 0; i < b.length; i++) { x = (Math.imul(x, 1103515245) + 12345) >>> 0; b[i] = x >>> 16; }
  return b; };
// zlib de « mo » Mo de zéros, sans jamais les garder en mémoire.
async function bombe(mo) {
  const d = createDeflate(), morceaux = [], zero = Buffer.alloc(MO);
  d.on("data", (c) => morceaux.push(c));
  for (let i = 0; i < mo; i++) if (!d.write(zero)) await once(d, "drain");
  d.end();
  await once(d, "end");
  return Buffer.concat(morceaux);
}
// Le plus de mémoire que ce processus a occupé, en Mo.
const memoire = () => Math.round(process.resourceUsage().maxRSS / 1024);
const refus = async (promesse, motif) => {
  try { await promesse; return "accepté au lieu d'être refusé"; }
  catch (e) { return motif.test(String(e && e.message)) ? null : "refusé, mais pas pour la bonne raison : " + (e && e.message); }
};

// ---------------------------------------------------------------- les cas (null = réussi, sinon ce qui cloche)
const CAS = {
  "fichier de 5 octets : refusé": async (pal) =>
    refus(pal.ouvrirSav(new Uint8Array(5)), /./),
  "PlZ qui annonce 3 Go : refusé avant d'ouvrir": async (pal) =>
    refus(pal.ouvrirSav(sav(3e9, "PlZ", deflateSync(Buffer.alloc(1000)))), /trop grosse/),
  "PlM qui annonce 2 Go : refusé avant de réserver la mémoire": async (pal) =>
    refus(pal.ouvrirSav(sav(0x7fffff00, "PlM", Buffer.alloc(64, 7))), /trop grosse/),
  "bombe zlib (400 Mo de zéros annoncés 1 Ko) : arrêtée sans tout ouvrir": async (pal) => {
    const r = await refus(pal.ouvrirSav(sav(1000, "PlZ", await bombe(400))), /taille décompressée inattendue/);
    const mo = memoire();
    return r || (mo > 300 ? "refusée, mais après avoir tout ouvert (" + mo + " Mo de mémoire)" : null);
  },
  "PlZ 0x32 (zlib deux fois) : lu jusqu'au bout du fichier": async (pal) => {
    const contenu = hasard(), fichier = savAncien(contenu);
    if (fichier.length <= 12 + new DataView(fichier.buffer).getUint32(4, true)) return "le fichier fabriqué n'est pas plus long que sa taille annoncée";
    try { return Buffer.compare(Buffer.from(await pal.ouvrirSav(fichier)), contenu) === 0 ? null : "contenu rendu différent du contenu de départ"; }
    catch (e) { return "refusé : " + (e && (e.message || e.code)); }
  },
  "PlZ 0x32 amputé de 1000 octets : refusé": async (pal) => {
    try { await pal.ouvrirSav(savAncien(hasard()).slice(0, -1000)); return "accepté au lieu d'être refusé"; }
    catch (e) { return null; }
  },
  "liste de 4 milliards d'octets dans un fichier de 100 octets : sautée sans remplir la mémoire": async (pal) => {
    const p = pal.lireGvas(new Uint8Array(gvas(tableau("X", "ByteProperty", 8, Buffer.concat([u32(0xffffffff), u32(0)])))));
    const mo = memoire();
    return p.X !== undefined ? "la liste a été lue" : mo > 300 ? "sautée, mais après " + mo + " Mo de mémoire" : null;
  },
  "structures qui débordent de leur taille annoncée : sautées": async (pal) => {
    let dedans = AUCUNE;
    for (let i = 0; i < 40; i++) dedans = prop("X", "StructProperty", 0, Buffer.concat([fstr("Inconnue"), Buffer.alloc(16), u8(0), dedans]));
    try { pal.lireGvas(new Uint8Array(gvas(dedans))); } catch (e) { /* illisible : refusé, c'est bon aussi */ }
    return null;
  },
  "3 millions de booléens : fichier refusé (trop d'éléments)": async (pal) => {
    try { pal.lireGvas(new Uint8Array(gvas(tableau("X", "BoolProperty", 4 + 3e6, Buffer.concat([u32(3e6), Buffer.alloc(3e6)]))))); return "lu en entier"; }
    catch (e) { return /trop d'éléments/.test(e.message) ? null : "refusé, mais pas pour la bonne raison : " + e.message; }
  },
  "guilde et base sans données brutes : le monde se lit quand même": async (pal) => {
    const guilde = Buffer.concat([Buffer.alloc(16, 1), enumeration("GroupType", "EPalGroupType", "EPalGroupType::Guild"), AUCUNE]);
    const base = Buffer.concat([Buffer.alloc(16, 2), AUCUNE]);
    const monde = gvas(structure("worldSaveData", "PalWorldSaveData", Buffer.concat([map("GroupSaveDataMap", [guilde]), map("BaseCampSaveData", [base]), AUCUNE])));
    const level = sav(monde.length, "PlZ", deflateSync(monde));
    try {
      const w = await pal.lireMondePalworld(async (c) => (c === "Level.sav" ? level : null), { "Level.sav": 1 });
      return Array.isArray(w.guildes) && w.guildes.length === 0 && w.bases.length === 0 ? null : "guildes ou bases inattendues : " + JSON.stringify([w.guildes, w.bases]);
    } catch (e) { return "la lecture du monde a échoué : " + e.message; }
  },
};
const lireVraiMonde = async (pal, dossier) => {
  const fichiers = {};
  const parcourir = (rel) => { for (const e of readdirSync(join(dossier, rel), { withFileTypes: true })) {
    const r = rel ? rel + "/" + e.name : e.name;
    if (e.isDirectory()) { if (e.name !== "backup") parcourir(r); } else fichiers[r] = 1; } };
  parcourir("");
  const w = await pal.lireMondePalworld(async (c) => { try { return new Uint8Array(readFileSync(join(dossier, c))); } catch (e) { return null; } }, fichiers);
  return w.joueurs.length > 0 && w.pals && w.pals.total > 0 ? null : "monde lu sans joueur ou sans pal";
};

// ---------------------------------------------------------------- un cas, dans son processus
if (troisieme === "--cas") {
  const pal = await import(pathToFileURL(resolve(depot, "app/src/worker/palworld.js")).href);
  let r;
  try { r = CAS[quatrieme] ? await CAS[quatrieme](pal) : await lireVraiMonde(pal, quatrieme); }
  catch (e) { r = "exception : " + (e && e.message); }
  console.log(r === null ? "REUSSI" : "RATE " + r);
  process.exit(0);
}

// ---------------------------------------------------------------- tous les cas
let ok = 0, ko = 0;
const lancer = (nom, argument) => {
  const p = spawnSync(process.execPath, [...process.execArgv, fileURLToPath(import.meta.url), depot, "--cas", argument], { encoding: "utf8", timeout: 30000 });
  const sortie = (p.stdout || "").trim().split("\n").pop();
  const bon = sortie === "REUSSI";
  console.log((bon ? "OK    " : "ECHEC ") + nom + (bon ? "" : " : " + (sortie.startsWith("RATE ") ? sortie.slice(5)
    : "n'a pas fini (boucle sans fin, mémoire ou plantage) " + String(p.stderr || "").trim().split("\n").pop().slice(0, 160))));
  bon ? ok++ : ko++;
};
for (const nom of Object.keys(CAS)) lancer(nom, nom);
if (troisieme) lancer("un vrai monde se lit toujours (" + troisieme + ")", troisieme);
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
