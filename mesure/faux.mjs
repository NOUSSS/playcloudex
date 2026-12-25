// Faux Worker : node faux.mjs <port> <monde> [adresse]. /regle?mode=premier|milieu|corps|reponse&objets=<combien de fichiers se figent>&apres=<à partir de la n-ième demande>&fois=<combien de fois chacun>
// &delai=<ms avant la réponse>&octets=<au milieu : où ça se fige>&tombe=<à la n-ième demande, tout se coupe net>&duree=<ms>&erreur=<n premières demandes en 500>. /compte rend et remet à zéro.
import http from "node:https"; import fs from "node:fs";
const [port, d, regle] = process.argv.slice(2), ou = undefined; let R = Object.fromEntries(new URLSearchParams(regle || "")), vus = new Map(), C, panne = 0; const socks = new Set(), zero = () => (C = { demandes: 0, entiers: 0, doublons: 0, connexions: 0 }), finis = new Set(); zero();
const srv = http.createServer({ pfx: fs.readFileSync(process.env.PFX), passphrase: "essai" }, (q, r) => { const u = new URL(q.url, "http://x");
  if (u.pathname === "/regle") { R = Object.fromEntries(u.searchParams); vus = new Map(); finis.clear(); zero(); return r.end("ok"); }
  if (u.pathname === "/compte") { r.end(JSON.stringify(C)); return zero(); }
  const m = /^\/objet\/([0-9a-f]{64})$/.exec(u.pathname);
  if (!m) { const f = `${d}/mondes/1.json`; return fs.existsSync(f) ? r.end(fs.readFileSync(f)) : (r.writeHead(404), r.end("{}")); }
  C.demandes++; if (R.tombe && C.demandes === +R.tombe) { panne = Date.now() + +R.duree; for (const s of socks) s.destroy(); return; }
  if (R.erreur && C.demandes <= +R.erreur) { r.writeHead(500); return r.end(); }
  const n = vus.get(m[1]) || 0, fige = (n || (C.demandes >= (R.apres || 0) && vus.size < (R.objets || 0))) && n < (R.fois || 1) && (vus.set(m[1], n + 1), true);
  if (q.method === "PUT") { if (fige && R.mode === "corps") return q.pause(); let t = 0; q.on("data", (b) => t += b.length); q.on("end", () => { if (fige && R.mode === "reponse") return; C.entiers++; r.end('{"ok":true}'); }); return; }
  if (fige && R.mode === "premier") return;
  const tard = R.tard && C.demandes >= +R.tard ? +R.tardms : 0;
  setTimeout(() => { const b = fs.readFileSync(`${d}/objets/${m[1]}.gz`); r.writeHead(200, { "content-type": "application/gzip", "content-length": b.length });
    if (fige) return r.write(b.subarray(0, Math.min(+R.octets || b.length >> 1, b.length - 1)));
    r.on("finish", () => { C.entiers++; if (finis.has(m[1])) C.doublons++; finis.add(m[1]); }); r.end(b); }, tard || +R.delai || 0);
}).on("connection", (s) => { if (Date.now() < panne) return s.resetAndDestroy(); C.connexions++; socks.add(s); s.on("close", () => socks.delete(s)); s.on("error", () => {}); }).listen(+port, () => console.log("prêt"));
srv.keepAliveTimeout = 120000; srv.on("tlsClientError", () => {});
