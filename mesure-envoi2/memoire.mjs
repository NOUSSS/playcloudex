// Mémoire de workerd pendant deux reconstructions de 16 Mo à la fois. R2 est tenu par CE processus (rien dans workerd).
// node memoire.mjs <dossier worker> <nom du cas> ; CALCUL_A_PART=1 : installation guidée
process.env.MINIFLARE_WORKERD_V8_FLAGS = "--expose-gc"; const ZERO = 0;
import http from "node:http"; import fs from "node:fs"; import { join } from "node:path"; import { createRequire } from "node:module"; import { execSync } from "node:child_process"; import { createHash, randomBytes } from "node:crypto"; import { gzipSync, gunzipSync } from "node:zlib";
const { Miniflare } = createRequire(process.env.MF + "/x.js")("miniflare");
const [dossier, cas] = process.argv.slice(2), S = 4096, Mo = 1 << 20, sha = (o) => createHash("sha256").update(o).digest("hex");
const objets = new Map(), CODE = "ABCD-EFGH-JKMN";
objets.set("registre/serveurs.json", Buffer.from(JSON.stringify({ supprimes: {}, serveurs: { essai: { nom: "Essai", code: CODE, adresses: {} } } })));
const r2 = http.createServer(async (q, s) => { const k = decodeURIComponent(q.url.slice(1)); if (q.method === "PUT") { const m = []; for await (const x of q) m.push(x); objets.set(k, Buffer.concat(m)); return s.end("ok"); }
  const o = objets.get(k); if (!o) { s.writeHead(404); return s.end(); } s.writeHead(200, { "content-length": o.length, "x-n": o.length }); s.end(q.method === "HEAD" ? undefined : o); });
await new Promise((ok) => r2.listen(0, "127.0.0.1", ok)); const R2 = "http://127.0.0.1:" + r2.address().port + "/";
const type = (f) => f.endsWith(".js") ? "ESModule" : f.endsWith(".wasm") ? "CompiledWasm" : "Text", vus = new Map();
(function lire(f) { if (vus.has(f)) return; const js = type(f) === "ESModule", contents = fs.readFileSync(join(dossier, f), js ? "utf8" : undefined);
  vus.set(f, { type: type(f), path: join(dossier, f), contents }); if (js) for (const m of contents.matchAll(/^import\b[^"']*["']\.\/([^"']+)["']/gm)) lire(m[1]); })("cloudex-serveurs.js");
const banc = `import W, { Coordinateur as C } from "./cloudex-serveurs.js"; export * from "./cloudex-serveurs.js"; const R = ${JSON.stringify(R2)}, a = (k) => R + encodeURIComponent(k);
const seau = { async get(k) { if (${!!process.env.GC} && globalThis.gc) gc(); const r = await fetch(a(k)); if (!r.ok) { await r.body?.cancel(); return null; } return { key: k, size: Number(r.headers.get("x-n")), body: r.body, text: () => r.text(), json: () => r.json(), arrayBuffer: () => r.arrayBuffer() }; },
 async head(k) { const r = await fetch(a(k), { method: "HEAD" }); return r.ok ? { key: k, size: Number(r.headers.get("x-n")) } : null; }, async put(k, v) { if (${!!process.env.GC} && globalThis.gc) gc(); await fetch(a(k), { method: "PUT", body: v }); return { key: k, size: v.length }; }, async delete() {}, async list() { return { objects: [], truncated: false }; } };
export class Coordinateur extends C { constructor(ctx, env) { super(ctx, { ...env, SEAU: seau }); } }
const ramasser = () => globalThis.gc && gc(); const dg = crypto.subtle.digest; if (${!!process.env.GC}) crypto.subtle.digest = function (...a) { ramasser(); return dg.apply(crypto.subtle, a); };
export default { fetch(q, env, ctx) { if (q.url.endsWith("/essai/gc")) { ramasser(); return new Response(typeof gc); } return W.fetch(q, { ...env, SEAU: seau }, ctx); } };`;
const mf = new Miniflare({ host: "127.0.0.1", port: 0, inspectorPort: 0, modulesRoot: dossier, modules: [{ type: "ESModule", path: join(dossier, "banc.js"), contents: banc }, ...vus.values()], compatibilityDate: "2026-06-01", compatibilityFlags: ["nodejs_compat"],
  durableObjects: { COORD: { className: "Coordinateur", useSQLite: true } }, bindings: { ADMIN: "admin-essai", DOMAINE: "exemple.fr", ZONE_DNS: "z", SITE: "https://cloudex.exemple.fr", ...(process.env.CALCUL_A_PART ? { CALCUL_A_PART: "1" } : {}) } });
const base = (await mf.ready).origin, pid = 0;
const ligne = () => 0;
// Tas V8 et mémoire des ArrayBuffer, vus par l'inspecteur, avec un ramassage forcé : ce qui est vraiment tenu.
const insp = await mf.getInspectorURL(); const liste = await (await fetch(new URL("/json", String(insp).replace("ws", "http")))).json();
const ws = new WebSocket(liste[0].webSocketDebuggerUrl); await new Promise((ok, non) => { ws.onopen = ok; ws.onerror = non; }); let id = 0; const att = new Map(); ws.onmessage = (m) => { const j = JSON.parse(m.data); if (att.has(j.id)) { att.get(j.id)(j.result || j.error); att.delete(j.id); } };
const dire = (t) => process.env.TRACE && console.error(new Date().toISOString().slice(17, 23), t); dire("inspecteur " + JSON.stringify(liste).slice(0, 300));
const cdp = (method) => new Promise((ok) => { att.set(++id, ok); ws.send(JSON.stringify({ id, method })); });
const zeros = cas.includes("zeros");
const region = () => { const r = randomBytes(16 * Mo); r.fill(0, 0, 2 * S); if (zeros) for (let i = 2; i < 4096; i += 2) r.fill(0, i * S + 1500, (i + 1) * S); else for (let i = 2; i < 4096; i++) r[i * S + 4] = 2; return r; };
const n = cas.includes("trois-quarts") ? 3072 : 40, paire = () => { const a = region(), b = Buffer.from(a), l = []; for (let k = 0; k < n; k++) { const i = 2 + Math.floor(k * 4093 / n); l.push(i); randomBytes(1400).copy(b, i * S + 8); }
  const anc = cas.includes("agrandie") ? a.subarray(0, a.length - S) : a; const li = cas.includes("agrandie") && !l.includes(4095) ? [...l, 4095] : l; const t = Buffer.alloc(4 + 4 * li.length); t.writeUInt32BE(li.length, 0); li.forEach((i, k) => t.writeUInt32BE(i, 4 + 4 * k));
  objets.set("essai/objets/" + sha(anc), gzipSync(anc, { level: 1 })); return { b, h: sha(b), ha: sha(anc), corps: gzipSync(Buffer.concat([t, ...li.map((i) => b.subarray(i * S, i * S + S))]), { level: 1 }) }; };
const put = (p) => fetch(base + "/objet/" + p.h + "/difference", { method: "PUT", body: p.corps, headers: { "x-code": CODE, "x-salon": "essai", "x-base": p.ha, "x-taille": String(p.b.length) } });
await fetch(base + "/etat", { headers: { "x-code": CODE } }).then((r) => r.text());

dire("prêt");
const mesures = [], tenus = [];
for (let tour = 0; tour < Number(process.env.TOURS || 4); tour++) { dire("tour " + tour); const ps = Array.from({ length: Number(process.env.FRONT || 2) }, paire); await fetch(base + "/essai/gc"); await new Promise((r) => setTimeout(r, 500)); const avant = ligne("VmRSS");
  dire("tour " + tour);
  let fini = false, max = 0; const sonde = process.env.SONDE ? (async () => { while (!fini) { const u = await cdp("Runtime.getHeapUsage"); max = Math.max(max, (u.usedSize + (u.embedderHeapUsedSize || 0) + (u.backingStorageSize || 0)) / Mo); } })() : null;
  const rs = await Promise.all(ps.map(put)); const st = await Promise.all(rs.map(async (r) => r.status + (r.ok ? "" : await r.text()))); fini = true; await sonde; const haut = ligne("VmHWM");
  for (let k = 0; k < ps.length; k++) if (rs[k].ok && sha(gunzipSync(objets.get("essai/objets/" + ps[k].h))) !== ps[k].h) st[k] = "FAUX"; mesures.push([st.join("+"), Math.round(avant), Math.round(haut), Math.round(haut - avant)]); tenus.push(Math.round(max)); objets.forEach((v, k) => { if (k.includes("/objets/")) objets.delete(k); }); }
console.log(cas, process.env.CALCUL_A_PART ? "(calcul à part)" : "", "statuts, RSS avant, pic, écart (Mo) :", mesures.map((m) => m.join(" ")).join(" | "), process.env.SONDE ? "; tas et tampons vus par V8, pic aux points d'attente : " + tenus.join(", ") : ""); ws.close(); await mf.dispose(); r2.close(); process.exit(0);
