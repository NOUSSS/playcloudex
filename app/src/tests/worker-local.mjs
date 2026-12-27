// Le vrai Worker cloudex-serveurs servi en local, R2 et Durable Objects en mémoire, pour les essais de l'appli compilée (mono).
// Serveurs « essai » et « palm » (Palworld) créés au départ ; sans code ou avec « ESSAI », c'est le premier. Routes /essai/… plus bas.
// Usage : node --import wasm-loader.mjs worker-local.mjs <port> <cloudex-serveurs.js>
import http from "node:http";
import { gzipSync, gunzipSync, deflateRawSync, inflateRawSync } from "node:zlib";

const [port, chemin] = process.argv.slice(2);
const heure = Date.now;
let avance = 0;
Date.now = () => heure() + avance;
const mod = await import(chemin);
const W = mod.default;
const objets = new Map(), metas = new Map();   // metas : customMetadata de chaque objet
let seauLa = true;
const R2 = {
  async get(k) { if (!objets.has(k)) return null; const v = objets.get(k);
    return { body: new Response(v).body, size: v.length, customMetadata: metas.get(k), async text() { return typeof v === "string" ? v : new TextDecoder().decode(v); },
      async json() { return JSON.parse(await this.text()); }, async arrayBuffer() { return v; } }; },
  async head(k) { return objets.has(k) ? { key: k, size: objets.get(k).length, customMetadata: metas.get(k) } : null; },
  async put(k, v, options) {
    if (options && options.onlyIf instanceof Headers && options.onlyIf.get("if-none-match") === "*" && objets.has(k)) return null;
    objets.set(k, typeof v === "string" ? v : new Uint8Array(await new Response(v).arrayBuffer())); metas.set(k, options && options.customMetadata); return { key: k }; },
  async delete(k) { for (const c of [].concat(k)) objets.delete(c); },
  async list({ prefix = "", delimiter } = {}) {
    const cles = [...objets.keys()].filter((k) => k.startsWith(prefix)), dossier = (k) => delimiter && k.indexOf(delimiter, prefix.length) + 1;
    return { objects: cles.filter((k) => !dossier(k)).map((key) => ({ key, size: objets.get(key).length, uploaded: new Date(), customMetadata: metas.get(key) })), truncated: false,
      delimitedPrefixes: [...new Set(cles.filter(dossier).map((k) => k.slice(0, dossier(k))))] };
  },
};
const SEAU = Object.fromEntries(Object.entries(R2).map(([n, f]) => [n, async (...a) => {
  if (!seauLa) throw new Error(n + ": The specified bucket does not exist. (10006)");
  return f(...a);
}]));
const env = { SEAU, ADMIN: "admin-essai", DOMAINE: "exemple.fr", ZONE_DNS: "zone-essai", SITE: "https://cloudex.exemple.fr" };
const instances = new Map();
env.COORD = {
  idFromName: (n) => n,
  get: (id) => {
    if (!instances.has(id)) {
      const st = new Map();
      const ctx = { storage: { get: async (k) => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } }, blockConcurrencyWhile: (f) => f() };
      instances.set(id, new mod.Coordinateur(ctx, env));
    }
    const o = instances.get(id);
    return { fetch: (r) => o.fetch(r) };
  },
};
const ctx = { waitUntil() {}, passThroughOnException() {} };
const appeler = (chemin, init) => W.fetch(new Request("http://local" + chemin, init), env, ctx);

for (const s of [{ id: "essai", nom: "Essai" }, { id: "palm", nom: "Palm", jeu: "palworld" }]) {
  const r = await appeler("/admin/serveur", { method: "POST", headers: { "x-admin": "admin-essai", "content-type": "application/json" }, body: JSON.stringify({ ...s, nouveau: true }) });
  if (!r.ok) throw new Error("création du serveur : " + r.status + " " + await r.text());
}
const crees = (await (await appeler("/admin/serveurs", { headers: { "x-admin": "admin-essai" } })).json()).serveurs;
const code = crees.essai.code;

const compte = { entiers: 0, empreintes: 0, morceaux: 0, troncons: 0, tronconsRendus: 0, octets: 0, octetsRendus: 0, listes: 0, refusMax: 0 };   // refusMax : la plus longue erreur ; entiers : PUT /objet ; morceaux : PUT …/difference ; listes : POST /monde
// Modes : « ancien » (Worker sans aucune différence), « sans-troncons », « corrompre » et « corrompre-troncons » (un octet changé en
// route : la région refaite n'est pas la bonne), « page-troncons » (une page d'antivirus à la place de la différence), « objets-lents » (une seconde avant chaque objet).
let mode = "";
http.createServer(async (req, res) => {
  const morceaux = [];
  for await (const m of req) morceaux.push(m);
  let corps = Buffer.concat(morceaux);
  const url = new URL(req.url, "http://local");
  const repondre = (statut, j) => { res.writeHead(statut, { "content-type": "application/json" }); res.end(JSON.stringify(j)); };
  if (url.pathname === "/essai/compte") return repondre(200, compte);
  if (url.pathname === "/essai/mode") { mode = url.searchParams.get("m") || ""; return repondre(200, { mode }); }
  if (url.pathname === "/essai/effacer") { const cle = url.searchParams.get("cle"); return repondre(200, { ok: objets.delete(cle || "essai/objets/" + url.searchParams.get("h")) }); }
  // ?la=0 : tout le bucket est effacé ; ?la=1 : recréé, vide.
  if (url.pathname === "/essai/seau") { seauLa = url.searchParams.get("la") === "1"; objets.clear(); return repondre(200, { ok: true }); }
  // L'horloge du Worker, qui garde le registre 30 s.
  if (url.pathname === "/essai/avancer") { avance += 1000 * url.searchParams.get("s"); return repondre(200, { ok: true }); }
  if (url.pathname === "/essai/codes") return repondre(200, { essai: code, palm: crees.palm.code });
  const difference = /^\/objet\/[0-9a-f]{64}\/difference$/.test(url.pathname);
  const troncons = /^\/objet\/[0-9a-f]{64}\/troncons$/.test(url.pathname);
  const abimer = (d) => { const b = inflateRawSync(d); b[b.length - 1] ^= 1; return deflateRawSync(b); };
  if ((difference || troncons) && mode === "ancien" || troncons && mode === "sans-troncons") return repondre(404, { erreur: "route" });
  if (troncons && req.method === "PUT") { compte.troncons++; compte.octets += corps.length; if (mode === "corrompre-troncons") corps = abimer(corps); }
  if (troncons && mode === "memoire-troncons") { res.writeHead(503); return res.end("error code: 1102"); }
  if (/^\/objet\/[0-9a-f]{64}$/.test(url.pathname) && req.method === "PUT") { compte.entiers++; compte.octets += corps.length; }
  if (url.pathname === "/monde" && req.method === "POST") compte.listes++;
  if (difference && req.method === "POST") { compte.empreintes++; compte.octets += corps.length; }
  if (difference && req.method === "PUT") {
    compte.morceaux++; compte.octets += corps.length;
    // Ce que répond Cloudflare d'un Worker à court de mémoire.
    if (mode === "memoire") { res.writeHead(503); return res.end("error code: 1102"); }
    if (mode === "corrompre") { const b = gunzipSync(corps); b[b.length - 1] ^= 1; corps = gzipSync(b); }
  }
  if (mode === "objets-lents" && req.method === "GET" && url.pathname.startsWith("/objet/")) await new Promise((f) => setTimeout(f, 1000));
  const entetes = new Headers();
  for (const [n, v] of Object.entries(req.headers)) if (typeof v === "string") entetes.set(n, v);
  if ((entetes.get("x-code") || "ESSAI") === "ESSAI") entetes.set("x-code", code);
  const rep = await appeler(url.pathname + url.search, { method: req.method, headers: entetes, body: corps.length ? corps : undefined });
  let rendu = Buffer.from(await rep.arrayBuffer());
  if (/^\/objet\//.test(url.pathname) && req.method === "GET") compte.octetsRendus += rendu.length;
  if (troncons && req.method === "GET" && rep.ok) { compte.tronconsRendus++; if (mode === "corrompre-troncons") { rendu = abimer(rendu); rep.headers.set("content-length", rendu.length); }
    if (mode === "page-troncons") { rendu = Buffer.from("<html>bloqué</html>"); rep.headers.set("content-length", rendu.length); } }
  if (!rep.ok) compte.refusMax = Math.max(compte.refusMax, rendu.length);
  res.writeHead(rep.status, Object.fromEntries(rep.headers));
  res.end(rendu);
}).listen(Number(port), "127.0.0.1", () => console.log("prêt"));
