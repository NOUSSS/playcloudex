// Le vrai Worker dans le vrai workerd, derrière une ligne lente, pour l'essai avec un vrai Paper (jamais fusionné).
// MF=<dossier où est installé miniflare> node vif-worker.mjs <port> <app/src/worker>
//   GET /essai/compte : requêtes par route depuis le dernier appel ; POST /essai/ligne?montant=&descendant= (octets par seconde)
import http from "node:http"; import fs from "node:fs"; import { join } from "node:path"; import { createRequire } from "node:module";
const { Miniflare } = createRequire(join(process.env.MF, "x.js"))("miniflare"), [port, dossier] = process.argv.slice(2), CODE = "ABCD-EFGH-JKMN";
const type = (f) => f.endsWith(".js") ? "ESModule" : f.endsWith(".wasm") ? "CompiledWasm" : "Text", vus = new Map();
(function lire(f) { if (vus.has(f)) return; const js = type(f) === "ESModule", contents = fs.readFileSync(join(dossier, f), js ? "utf8" : undefined);
  vus.set(f, { type: type(f), path: join(dossier, f), contents }); if (js) for (const m of contents.matchAll(/^import\b[^"']*["']\.\/([^"']+)["']/gm)) lire(m[1]); })("cloudex-serveurs.js");
const mf = new Miniflare({ host: "127.0.0.1", port: 0, modulesRoot: dossier, modules: [...vus.values()], compatibilityDate: "2026-06-01", compatibilityFlags: ["nodejs_compat"], r2Buckets: { SEAU: "jeu" }, durableObjects: { COORD: { className: "Coordinateur", useSQLite: true } },
  bindings: { ADMIN: "admin-essai", DOMAINE: "exemple.fr", ZONE_DNS: "z", SITE: "https://cloudex.exemple.fr", ...(process.env.CALCUL_A_PART ? { CALCUL_A_PART: "1" } : {}) } });
const base = (await mf.ready).origin; await (await mf.getR2Bucket("SEAU")).put("registre/serveurs.json", JSON.stringify({ supprimes: {}, serveurs: { essai: { nom: "Essai", code: CODE, adresses: {} } } }));
const agent = new http.Agent({ keepAlive: false }), sens = { montant: { debit: 0, libre: 0 }, descendant: { debit: 0, libre: 0 } }; let c = {};
const passer = async (s, n) => { if (!s.debit) return; const t = Date.now(); s.libre = Math.max(s.libre, t) + n / s.debit * 1000; if (s.libre > t) await new Promise((r) => setTimeout(r, s.libre - t)); };
http.createServer({ highWaterMark: 16384 }, async (q, s) => { const u = new URL(q.url, base), m = [];
  if (u.pathname === "/essai/ligne") { for (const k in sens) sens[k].debit = Number(u.searchParams.get(k) || 0); s.end("{}"); return; }
  if (u.pathname === "/essai/compte") { s.end(JSON.stringify(c)); c = {}; return; }
  try { for await (const x of q) for (let i = 0; i < x.length; i += 16384) { const y = x.subarray(i, i + 16384); await passer(sens.montant, y.length); m.push(y); } } catch { return; }
  const corps = Buffer.concat(m), h = { ...q.headers, "x-code": CODE }; delete h.host; delete h["transfer-encoding"]; if (corps.length) h["content-length"] = corps.length;
  const v = http.request(base + q.url, { method: q.method, headers: h, agent }, async (a) => { const k = q.method + " " + u.pathname.replace(/[0-9a-f]{64}/, "H"), e = c[k + " " + a.statusCode] ??= { n: 0, monte: 0, descend: 0 }; e.n++; e.monte += corps.length;
    delete a.headers["transfer-encoding"]; delete a.headers.connection; delete a.headers["keep-alive"]; s.writeHead(a.statusCode, a.headers); for await (const x of a) for (let i = 0; i < x.length; i += 16384) { const y = x.subarray(i, i + 16384); e.descend += y.length; await passer(sens.descendant, y.length); if (!s.write(y)) await new Promise((r) => { s.once("drain", r); s.once("close", r); }); } s.end(); });
  v.on("error", () => s.destroy()); v.end(corps); }).listen(Number(port), process.env.HOTE || "127.0.0.1", () => console.log("pret"));
process.on("SIGTERM", async () => { await mf.dispose(); process.exit(0); });
