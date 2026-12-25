// Monde synthétique : node monde.mjs <dossier> <régions> <Ko par région>
// Écrit objets/<sha256>.gz (gzip niveau 1, comme l'appli) et mondes/<g>.json. g1 : monde entier ; g2 : 1 % des régions
// ont changé (30 tronçons sur 1024, plus entities/poi des mêmes) ; g3 : 10 %.
import { randomFillSync, createHash } from "node:crypto";
import { gzip } from "node:zlib";
import { promisify } from "node:util";
import fs from "node:fs"; import path from "node:path";
const gz = promisify(gzip), [d, N, ko] = [process.argv[2], +process.argv[3], +process.argv[4]];
fs.mkdirSync(d + "/objets", { recursive: true }); fs.mkdirSync(d + "/mondes", { recursive: true });
const sha = (b) => createHash("sha256").update(b).digest("hex");
// Tronçons (octets au hasard = déjà compressés par le jeu), chacun complété de zéros à 4 Kio : 0 à 4 Kio de bourrage.
function region(octets) { const n = Math.max(4, Math.round(octets / 4096)), b = Buffer.alloc(n * 4096); let s = 2;
  while (s < n) { const k = Math.min(n - s, 1 + (Math.random() * 3 | 0)); randomFillSync(b, s * 4096, k * 4096 - (Math.random() * 4096 | 0)); s += k; } return b; }
function retouche(b) { const c = Buffer.from(b), n = c.length / 4096; for (let i = 0; i < Math.max(1, n * 0.03); i++) randomFillSync(c, (2 + (Math.random() * (n - 2) | 0)) * 4096, 3000); return c; }
async function ranger(b) { const h = sha(b), f = path.join(d, "objets", h + ".gz"); if (!fs.existsSync(f)) fs.writeFileSync(f, await gz(b, { level: 1 })); return { h, t: b.length }; }
const g1 = {}, cote = Math.ceil(Math.sqrt(N)), gardes = new Map();
const change2 = Math.max(1, Math.round(N * 0.01)), change3 = Math.max(1, Math.round(N * 0.1));
const taches = [];
for (let i = 0; i < N; i++) for (const [s, t] of [["region", ko], ["entities", ko / 20], ["poi", ko / 60]]) taches.push([i, s, t]);
async function faire() { for (let t; (t = taches.shift());) { const [i, s, k] = t, rel = `world/${s}/r.${i % cote}.${i / cote | 0}.mca`, b = region(k * 1024); if (i < change3) gardes.set(rel, b); g1[rel] = await ranger(b); } }
await Promise.all([faire(), faire()]);
for (let i = 0; i < 250; i++) { const b = Buffer.alloc(500 + Math.random() * 20000 | 0); randomFillSync(b, 0, b.length >> 1); g1[(i < 90 ? "world/players/data/" : i < 150 ? "world/data/" : "plugins/p/") + i + ".dat"] = await ranger(b); }
{ const b = Buffer.alloc(50e6); randomFillSync(b); g1["server.jar"] = await ranger(b); }
const ecrire = (g, f) => fs.writeFileSync(`${d}/mondes/${g}.json`, JSON.stringify({ generation: g, date: 1766600000000 + g, par: "Ami", fichiers: f }));
ecrire(1, g1);
for (const [g, n] of [[2, change2], [3, change3]]) { const f = { ...g1 };
  for (let i = 0; i < n; i++) for (const s of ["region", "entities", "poi"]) { const rel = `world/${s}/r.${i % cote}.${i / cote | 0}.mca`; f[rel] = await ranger(retouche(gardes.get(rel))); }
  for (let i = 0; i < 12; i++) { const b = Buffer.alloc(9000); randomFillSync(b); f["world/players/data/" + i + ".dat"] = await ranger(b); }
  ecrire(g, f); }
console.log(d, Object.keys(g1).length, "fichiers", (Object.values(g1).reduce((a, f) => a + f.t, 0) / 1e6 | 0) + " Mo");
