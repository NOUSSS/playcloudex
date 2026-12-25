// Le vrai Worker en local (dérivé de worker-local.mjs), avec comptage et délais simulés.
//   GET /essai/compte (et ?zero=1 : remet à zéro après) ; POST /essai/reglages?rtt=&r2=&debit= (ms, ms, octets/s montants)
//   POST /essai/semer : corps { fichiers } ; pose un faux objet vide pour chaque empreinte (jamais relu)
//   POST /essai/oublier : efface les objets que la génération courante ne cite pas (mémoire du banc)
// Usage : node --import <tests>/wasm-loader.mjs worker-mesure.mjs <port> <cloudex-serveurs.js>
import http from "node:http"; import https from "node:https"; import fs from "node:fs";
const [port, chemin] = process.argv.slice(2);
if (!crypto.DigestStream) crypto.DigestStream = class extends WritableStream {
  constructor(algo) { const morceaux = []; let fini; const digest = new Promise((r) => { fini = r; });
    super({ write(m) { morceaux.push(m); }, async close() { fini(await crypto.subtle.digest(algo, Buffer.concat(morceaux))); } }); this.digest = digest; }
};
const W = (await import(chemin)), objets = new Map(), VIDE = Buffer.alloc(0);
const dormir = (ms) => ms > 0 ? new Promise((r) => setTimeout(r, ms)) : null;
let rtt = 0, r2ms = 0, debit = 0, libreA = 0;
let c; const zero = () => { c = { http: {}, statuts: {}, recus: 0, rendus: 0, r2: { head: 0, get: 0, put: 0, list: 0 }, r2lus: 0, r2ecrits: 0, connexions: 0, cpu0: process.cpuUsage() }; }; zero();
const taille = (v) => typeof v === "string" ? Buffer.byteLength(v) : v.length;
const R2 = {
  async get(k) { c.r2.get++; await dormir(r2ms); if (!objets.has(k)) return null; const v = objets.get(k); c.r2lus += taille(v);
    return { body: new Response(v).body, size: taille(v), etag: "e", async text() { return typeof v === "string" ? v : new TextDecoder().decode(v); },
      async json() { return JSON.parse(await this.text()); }, async arrayBuffer() { return v; } }; },
  async head(k) { c.r2.head++; await dormir(r2ms); return objets.has(k) ? { key: k, size: taille(objets.get(k)) } : null; },
  async put(k, v, options) { c.r2.put++;
    if (options && options.onlyIf instanceof Headers && options.onlyIf.get("if-none-match") === "*" && objets.has(k)) return null;
    const o = typeof v === "string" ? v : new Uint8Array(await new Response(v).arrayBuffer()); c.r2ecrits += taille(o); await dormir(r2ms); objets.set(k, o); return { key: k }; },
  async delete(k) { for (const x of [].concat(k)) objets.delete(x); },
  async list({ prefix = "", delimiter, cursor, limit = 1000 } = {}) { c.r2.list++; await dormir(r2ms);
    const cles = [...objets.keys()].filter((k) => k.startsWith(prefix)).sort(), dossier = (k) => delimiter && k.indexOf(delimiter, prefix.length) + 1;
    const plats = cles.filter((k) => !dossier(k)), debut = Number(cursor || 0), page = plats.slice(debut, debut + limit);
    return { objects: page.map((key) => ({ key, size: taille(objets.get(key)), uploaded: new Date() })), truncated: debut + limit < plats.length, cursor: String(debut + limit),
      delimitedPrefixes: [...new Set(cles.filter(dossier).map((k) => k.slice(0, dossier(k))))] }; },
};
const env = { SEAU: R2, ADMIN: "admin-essai", DOMAINE: "exemple.fr", ZONE_DNS: "z", SITE: "https://cloudex.exemple.fr" };
const instances = new Map();
env.COORD = { idFromName: (n) => n, get: (id) => { if (!instances.has(id)) { const st = new Map();
  instances.set(id, new W.Coordinateur({ storage: { get: async (k) => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } }, blockConcurrencyWhile: (f) => f() }, env)); }
  const o = instances.get(id); return { fetch: (r) => o.fetch(r) }; } };
const ctx = { waitUntil() {}, passThroughOnException() {} };
const appeler = (ch, init) => W.default.fetch(new Request("http://local" + ch, init), env, ctx);
await appeler("/admin/serveur", { method: "POST", headers: { "x-admin": "admin-essai", "content-type": "application/json" }, body: JSON.stringify({ id: "essai", nom: "Essai", nouveau: true }) });
const code = (await (await appeler("/admin/serveurs", { headers: { "x-admin": "admin-essai" } })).json()).serveurs.essai.code;
const neuves = new WeakSet();
const s = (process.env.PFX ? (f) => https.createServer({ pfx: fs.readFileSync(process.env.PFX), passphrase: "essai" }, f) : http.createServer)(async (req, res) => {
  const m = []; for await (const x of req) m.push(x);
  const corps = Buffer.concat(m), url = new URL(req.url, "http://local");
  const dire = (j) => { res.writeHead(200, { "content-type": "application/json" }); res.end(JSON.stringify(j)); };
  if (url.pathname === "/essai/compte") { const u = process.cpuUsage(c.cpu0), r = { ...c, cpuMs: (u.user + u.system) / 1000 }; delete r.cpu0; dire(r); if (url.searchParams.get("zero")) zero(); return; }
  if (url.pathname === "/essai/reglages") { const n = (x) => Number(url.searchParams.get(x) || 0); rtt = n("rtt"); r2ms = n("r2"); debit = n("debit"); return dire({ rtt, r2ms, debit }); }
  if (url.pathname === "/essai/semer") { for (const f of Object.values(JSON.parse(corps).fichiers)) if (!objets.has("essai/objets/" + f.h)) objets.set("essai/objets/" + f.h, VIDE); return dire({ ok: true }); }
  if (url.pathname === "/essai/oublier") { const gens = [...objets.keys()].filter((k) => k.startsWith("essai/mondes/")).sort((a, b) => parseInt(b.split("/")[2]) - parseInt(a.split("/")[2]));
    const la = new Set(Object.values(JSON.parse(objets.get(gens[0])).fichiers).map((f) => "essai/objets/" + f.h));
    for (const k of [...objets.keys()]) if (k.startsWith("essai/objets/") && !la.has(k)) objets.delete(k); for (const k of gens.slice(1)) objets.delete(k); return dire({ objets: objets.size }); }
  if (!neuves.has(req.socket)) { neuves.add(req.socket); c.connexions++; await dormir(3 * rtt); }   // TCP + TLS 1.2
  if (debit) { const t = Date.now(); libreA = Math.max(libreA, t) + corps.length / debit * 1000; await dormir(libreA - t); }
  await dormir(rtt);
  const cle = req.method + " " + url.pathname.replace(/[0-9a-f]{64}/, "H"); c.http[cle] = (c.http[cle] || 0) + 1; c.recus += corps.length;
  const h = new Headers(); for (const [n, v] of Object.entries(req.headers)) if (typeof v === "string") h.set(n, v);
  if ((h.get("x-code") || "ESSAI") === "ESSAI") h.set("x-code", code);
  const rep = await appeler(url.pathname + url.search, { method: req.method, headers: h, body: corps.length ? corps : undefined });
  const b = Buffer.from(await rep.arrayBuffer()); c.rendus += b.length; c.statuts[rep.status] = (c.statuts[rep.status] || 0) + 1;
  res.writeHead(rep.status, Object.fromEntries(rep.headers)); res.end(b);
}); s.keepAliveTimeout = 90000; s.listen(Number(port), "127.0.0.1", () => console.log("prêt"));
