// Monde de N régions pleines, faites comme les vraies : tronçons zlib d'environ 7 Ko, secteurs finis par des zéros. node monde.mjs <dossier> <N>
import fs from "node:fs"; import zlib from "node:zlib"; import path from "node:path"; import { randomBytes } from "node:crypto";
const [d, N] = process.argv.slice(2), liste = [];
for (const s of ["region", "entities"]) fs.mkdirSync(path.join(d, "world", s), { recursive: true });
for (let r = 0; r < Number(N); r++) for (const [s, taille, combien] of [["region", 6500, 1024], ["entities", 900, 60]]) {
  const t = Buffer.alloc(8192), l = [t]; let ou = 2;
  for (let i = 0; i < combien; i++) { const o = Buffer.concat([randomBytes(taille + (i * 37) % 2500), Buffer.from("LastUpdate"), Buffer.alloc(3000)]), z = zlib.deflateSync(o, { level: 6 }), n = Math.ceil((z.length + 5) / 4096), b = Buffer.alloc(n * 4096); b.writeUInt32BE(z.length + 1); b[4] = 2; z.copy(b, 5); t.writeUInt32BE((ou << 8 | n) >>> 0, 4 * i); t.writeUInt32BE(1.8e9, 4096 + 4 * i); l.push(b); ou += n; }
  fs.writeFileSync(path.join(d, "world", s, `r.${r}.0.mca`), Buffer.concat(l)); if (s === "region") liste.push(`world/region/r.${r}.0.mca`); }
fs.writeFileSync(d + "-region.json", JSON.stringify(liste)); console.log(N, "régions,", fs.statSync(path.join(d, liste[0])).size >> 10, "Ko chacune");
