// Faux Worker : node nuage-local.mjs <port> <dossier du monde>. Réglages : /regle?delai=<ms avant la réponse>&debit=<octets/s, 0 : libre>
// &coupe=<n : à la n-ième demande d'objet, toutes les connexions tombent pendant duree ms>&duree=&fige=<n : le n-ième objet ne finit jamais>. /compte rend et remet à zéro.
import http from "node:http"; import https from "node:https"; import fs from "node:fs";
const creer = (f) => process.env.PFX ? https.createServer({ pfx: fs.readFileSync(process.env.PFX), passphrase: "essai" }, f) : http.createServer(f); let depose = new Set();
const [port, d] = process.argv.slice(2);
let R = { delai: 0, debit: 0, coupe: 0, duree: 0, fige: 0 }, C, credit = 0, enPanne = 0; const socks = new Set();
const zero = () => (C = { objets: 0, autres: 0, octets: 0, connexions: 0, tls: 0, tlsReprises: 0, expect: 0, recus: 0, ensemble: 0, maxi: 0 }); zero();
const pause = (ms) => new Promise((r) => setTimeout(r, ms));
let libre = 0; // seau à jetons commun à toutes les connexions
async function place(n) { if (!R.debit) return; const t = performance.now(), dep = Math.max(t, libre); libre = dep + n / R.debit * 1000; if (dep > t + 2) await pause(dep - t); }
creer(async (q, r) => {
  const u = new URL(q.url, "http://x");
  if (u.pathname === "/regle") { for (const k in R) R[k] = +(u.searchParams.get(k) || 0); libre = 0; zero(); return r.end("ok"); }
  if (u.pathname === "/compte") { const c = JSON.stringify(C); zero(); return r.end(c); }
  if (u.pathname === "/liste") return r.end(JSON.stringify(fs.readdirSync(d + "/objets").filter((f) => fs.statSync(d + "/objets/" + f).size < 100000).slice(0, 500).map((f) => f.slice(0, 64))));
  if (u.pathname === "/__down") { const b = Buffer.alloc(+u.searchParams.get("bytes"), 7); r.writeHead(200, { "content-length": b.length }); return r.end(b); }
  if (q.method !== "GET") { const obj = q.method === "PUT"; if (obj) { C.objets++; C.maxi = Math.max(C.maxi, ++C.ensemble); r.on("close", () => C.ensemble--); } else C.autres++;
    const p = []; for await (const x of q) { C.recus += x.length; if (u.pathname === "/monde") p.push(x); } if (R.delai) await pause(R.delai);
    const dire = (s, o) => { r.writeHead(s, { "content-type": "application/json" }); r.end(JSON.stringify(o)); };
    if (obj) { depose.add(u.pathname.slice(7, 71)); return dire(200, { ok: true }); }
    if (u.pathname === "/monde") { const h = [...new Set(Object.values(JSON.parse(Buffer.concat(p)).fichiers).map((f) => f.h))].filter((x) => !depose.has(x)); if (h.length) return dire(409, { manquants: h }); depose = new Set(); return dire(200, { generation: 1, majMonde: Date.now() }); }
    return dire(200, { ok: true }); }
  const m = /^\/objet\/([0-9a-f]{64})$/.exec(u.pathname);
  let f = m ? `${d}/objets/${m[1]}.gz` : u.pathname === "/monde" ? `${d}/mondes/${u.searchParams.get("generation")}.json` : null;
  if (m) { C.objets++; C.maxi = Math.max(C.maxi, ++C.ensemble); r.on("close", () => C.ensemble--); } else C.autres++;
  if (m && R.coupe && C.objets === R.coupe) { enPanne = Date.now() + R.duree; for (const s of socks) s.destroy(); return; }
  const n = C.objets;
  if (R.delai) await pause(R.delai);
  if (!f || !fs.existsSync(f)) { r.writeHead(404); return r.end("{}"); }
  const b = await fs.promises.readFile(f);
  r.writeHead(200, { "content-type": m ? "application/gzip" : "application/json", "content-length": b.length });
  if (m && R.fige && n === R.fige) { r.write(b.subarray(0, b.length >> 1)); return; }
  C.octets += b.length;
  if (!R.debit) return r.end(b);
  for (let i = 0; i < b.length && !r.destroyed; i += 65536) { await place(Math.min(65536, b.length - i)); if (!r.write(b.subarray(i, i + 65536))) await new Promise((k) => { r.once("drain", k); r.once("close", k); }); }
  r.end();
}).on("checkContinue", function (q, r) { C.expect++; r.writeContinue(); this.emit("request", q, r); }).on("secureConnection", (s) => { C.tls++; if (s.isSessionReused()) C.tlsReprises++; }).on("connection", (s) => { if (Date.now() < enPanne) return s.destroy(); s.setNoDelay(true); C.connexions++; socks.add(s); s.on("close", () => socks.delete(s)); s.on("error", () => {}); }).listen(+port, "127.0.0.1", function () { this.keepAliveTimeout = 90000; console.log("prêt"); });
