// Le vrai Worker dans le vrai workerd (miniflare@4), R2 compris, derrière un relais qui ajoute RTT et débit et compte.
//   GET /essai/compte[?zero=1] ; POST /essai/reglages?rtt=&r2=&debit= ; POST /essai/semer ; POST /essai/oublier ; POST /essai/effacer?cle=
//   POST /essai/coupe?apres=N : coupe la prise à la Nième requête reçue ensuite, et toutes les suivantes, jusqu'à ?apres=0
// node workerd-mesure.mjs <port> <dossier worker>
import http from "node:http"; import fs from "node:fs"; import { join } from "node:path"; import { createRequire } from "node:module"; import { execSync } from "node:child_process";
const { Miniflare } = createRequire(process.env.MF + "/x.js")("miniflare");
const [port, dossier] = process.argv.slice(2);
const type = (f) => f.endsWith(".js") ? "ESModule" : f.endsWith(".wasm") ? "CompiledWasm" : "Text", vus = new Map();
(function lire(f) { if (vus.has(f)) return; const js = type(f) === "ESModule", contents = fs.readFileSync(join(dossier, f), js ? "utf8" : undefined);
  vus.set(f, { type: type(f), path: join(dossier, f), contents }); if (js) for (const m of contents.matchAll(/^import\b[^"']*["']\.\/([^"']+)["']/gm)) lire(m[1]); })("cloudex-serveurs.js");
const banc = `import W, { Coordinateur as C } from "./cloudex-serveurs.js"; export * from "./cloudex-serveurs.js";
let r2ms = 0, c; const zero = () => { c = { head: 0, get: 0, put: 0, list: 0, delete: 0, lus: 0, ecrits: 0 }; }; zero();
const dormir = (ms) => ms > 0 ? new Promise((r) => setTimeout(r, ms)) : null;
const seau = (s) => ({ async get(...a) { c.get++; await dormir(r2ms); const o = await s.get(...a); if (o) c.lus += o.size; return o; }, async head(...a) { c.head++; await dormir(r2ms); return s.head(...a); },
  async put(k, v, o) { c.put++; const r = await s.put(k, v, o); if (r) c.ecrits += r.size; await dormir(r2ms); return r; }, async delete(...a) { c.delete++; return s.delete(...a); }, async list(...a) { c.list++; await dormir(r2ms); return s.list(...a); } });
export class Coordinateur extends C { constructor(ctx, env) { super(ctx, { ...env, SEAU: seau(env.SEAU) }); } }
export default { async fetch(q, env) { const u = new URL(q.url), S = env.SEAU;
  if (u.pathname === "/essai/compte") { const r = { ...c }; if (u.searchParams.get("zero")) zero(); return Response.json(r); }
  if (u.pathname === "/essai/reglages") { r2ms = Number(u.searchParams.get("r2") || 0); return Response.json({}); }
  if (u.pathname === "/essai/semer") { const h = [...new Set(Object.values((await q.json()).fichiers).map((f) => f.h))]; for (let i = 0; i < h.length; i += 40) await Promise.all(h.slice(i, i + 40).map(async (x) => (await S.head("essai/objets/" + x)) || S.put("essai/objets/" + x, ""))); return Response.json({ n: h.length }); }
  if (u.pathname === "/essai/effacer") { await S.delete(u.searchParams.get("cle")); return Response.json({}); }
  if (u.pathname === "/essai/oublier") { const l = async (p) => { const t = []; let k; do { const g = await S.list({ prefix: p, cursor: k }); t.push(...g.objects.map((o) => o.key)); k = g.truncated ? g.cursor : undefined; } while (k); return t; };
    const g = (await l("essai/mondes/")).sort((a, b) => parseInt(b.split("/")[2]) - parseInt(a.split("/")[2])), la = new Set(Object.values((await (await S.get(g[0])).json()).fichiers).map((f) => "essai/objets/" + f.h));
    const x = [...(await l("essai/objets/")).filter((k) => !la.has(k)), ...g.slice(1)]; for (let i = 0; i < x.length; i += 500) await S.delete(x.slice(i, i + 500)); return Response.json({ effaces: x.length }); }
  return W.fetch(q, { ...env, SEAU: seau(S) }); } };`;
const mf = new Miniflare({ host: "127.0.0.1", port: 0, modulesRoot: dossier, modules: [{ type: "ESModule", path: join(dossier, "banc.js"), contents: banc }, ...vus.values()], compatibilityDate: "2026-06-01", compatibilityFlags: ["nodejs_compat"],
  r2Buckets: { SEAU: "jeu" }, durableObjects: { COORD: { className: "Coordinateur", useSQLite: true } }, bindings: { ADMIN: "admin-essai", DOMAINE: "exemple.fr", ZONE_DNS: "z", SITE: "https://cloudex.exemple.fr", ...(process.env.CALCUL_A_PART ? { CALCUL_A_PART: "1" } : {}) } });
const base = (await mf.ready).origin, CODE = "ABCD-EFGH-JKMN";
const cpu = () => 0;
await (await mf.getR2Bucket("SEAU")).put("registre/serveurs.json", JSON.stringify({ supprimes: {}, serveurs: { essai: { nom: "Essai", code: CODE, adresses: {} } } }));
const agent = new http.Agent({ keepAlive: false }), dormir = (ms) => ms > 0 ? new Promise((r) => setTimeout(r, ms)) : null;
const vers = (methode, chemin, entetes, corps) => new Promise((ok, non) => { const v = http.request(base + chemin, { method: methode, headers: entetes, agent }, async (a) => { const m = []; for await (const x of a) m.push(x); ok({ statut: a.statusCode, entetes: a.headers, corps: Buffer.concat(m) }); }); v.on("error", non); v.end(corps); });
let rtt = 0, debit = 0, libreA = 0, coupe = -1, c; const zero = () => { c = { http: {}, statuts: {}, recus: 0, rendus: 0, connexions: 0, cpu0: cpu() }; }; zero(); const neuves = new WeakSet();
const s = http.createServer(async (req, res) => { const u = new URL(req.url, base), m = []; try { for await (const x of req) m.push(x); } catch (e) { return; } const corps = Buffer.concat(m), dire = (j) => { res.writeHead(200, { "content-type": "application/json" }); res.end(JSON.stringify(j)); };
  if (u.pathname.startsWith("/essai/")) {
    if (u.pathname === "/essai/coupe") { coupe = Number(u.searchParams.get("apres")) || -1; return dire({ coupe }); }
    if (u.pathname === "/essai/reglages") { const n = (x) => Number(u.searchParams.get(x) || 0); rtt = n("rtt"); debit = n("debit"); }
    const r = await vers(req.method, req.url, { "content-length": corps.length }, corps); if (r.statut !== 200) return res.writeHead(500).end(r.corps);
    if (u.pathname !== "/essai/compte") return dire(JSON.parse(r.corps)); const { cpu0, ...x } = c; dire({ ...x, cpuMs: cpu() - cpu0, r2: JSON.parse(r.corps) }); if (u.searchParams.get("zero")) zero(); return; }
  if (coupe > 0 && --coupe === 0) coupe = -2; if (coupe === -2) return req.socket.destroy();
  if (!neuves.has(req.socket)) { neuves.add(req.socket); c.connexions++; await dormir(3 * rtt); }
  if (debit) { const t = Date.now(); libreA = Math.max(libreA, t) + corps.length / debit * 1000; await dormir(libreA - t); } await dormir(rtt);
  const cle = req.method + " " + u.pathname.replace(/[0-9a-f]{64}/, "H"); c.http[cle] = (c.http[cle] || 0) + 1; c.recus += corps.length; if (process.env.TRACE) console.log(cle, corps.length, new Date().toISOString().slice(17, 23));
  const h = { ...req.headers, "x-code": CODE }; delete h.host; delete h["transfer-encoding"]; h["content-length"] = corps.length; const r = await vers(req.method, req.url, h, corps);
  c.rendus += r.corps.length; c.statuts[r.statut] = (c.statuts[r.statut] || 0) + 1; delete r.entetes["transfer-encoding"]; delete r.entetes.connection; delete r.entetes["keep-alive"]; res.writeHead(r.statut, r.entetes); res.end(r.corps); });
s.keepAliveTimeout = 90000; s.listen(Number(port), "127.0.0.1", () => console.log("prêt")); process.on("SIGTERM", async () => { await mf.dispose(); process.exit(0); });
