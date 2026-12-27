// node --import <wasm-loader> hasard.mjs <regions.js> <sortie> <graine> : <k>.dif refait par le Worker, <k>.rdif écrit par lui, et des différences abîmées
import fs from "node:fs"; import { join } from "node:path"; import { pathToFileURL } from "node:url"; import { inflateRawSync, deflateRawSync } from "node:zlib";
const [mod, d, graine] = process.argv.slice(2), { appliquer, difference } = await import(pathToFileURL(mod));
let g = Number(graine) + 1; const h = (n) => (g = (g * 1103515245 + 12345) % 2147483648, Math.floor(g / 2147483648 * n));
const par = {}, note = (k, q, n = 1) => { (par[k] ??= {})[q] = ((par[k] ??= {})[q] || 0) + n; }; let pire = 0, pireR = 0;
for (const f of fs.readdirSync(d).filter((f) => f.endsWith(".a")).sort()) { const k = join(d, f.slice(0, -2)), genre = f.split("-")[1].slice(0, -2), a = new Uint8Array(fs.readFileSync(k + ".a")), b = fs.readFileSync(k + ".b"); note(genre, "paires"); note(genre, "ko", b.length >> 10);
  if (fs.existsSync(k + ".dif")) { const z = fs.readFileSync(k + ".dif"); const t = performance.now(); let r; try { r = Buffer.compare(appliquer(a, z, b.length), b) ? "ENVOI AUTRE" : "envoi pareil"; } catch (e) { r = "ENVOI REFUS " + e.message; } pire = Math.max(pire, performance.now() - t); note(genre, r); note(genre, "envoi ko", z.length / 1024);
    for (let i = 0; i < 3; i++) { let y; if (i === 0) { y = Buffer.from(z); y[h(y.length)] ^= 1 << h(8); } else { const o = inflateRawSync(z); for (let j = 0; j <= h(4); j++) o[i === 1 ? h(Math.min(o.length, 8 + new DataView(o.buffer, o.byteOffset).getInt32(4, true))) : h(o.length)] = h(256); y = deflateRawSync(o, { level: 1 }); }
      let q; try { q = Buffer.compare(appliquer(a, y, b.length), b) ? "abîmée, région fausse (le sha256 la refuse)" : "abîmée, sans effet"; } catch (e) { q = "abîmée, refusée"; } note("(dégâts)", q); }
  } else note(genre, "envoi nul");
  const t = performance.now(); let r; try { r = difference(a, new Uint8Array(b)); } catch (e) { note(genre, "RECEPTION ERREUR " + e.message); continue; } pireR = Math.max(pireR, performance.now() - t); if (!r) { note(genre, "réception nulle"); continue; } note(genre, "réception ko", r.length / 1024); fs.writeFileSync(k + ".rdif", r); }
for (const k in par) { for (const q in par[k]) par[k][q] = Math.round(par[k][q]); console.log("W", k, JSON.stringify(par[k])); } console.log("T", Math.round(pire), Math.round(pireR));
