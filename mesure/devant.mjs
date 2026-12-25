// Devant deux ou trois faux sites (ancien, neuf, suivante) : pannes voulues, lien lent, journal des demandes, canal qui dit « PC ouvert ».
import http from "node:http"; import { createHash } from "node:crypto"; import { brotliCompressSync, constants } from "node:zlib";
const pcs = [{ pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, distance: true, sait: ["heberger", "joueursLire"], serveurs: ["essai"], etat: null }];
const dormir = (ms) => new Promise((o) => setTimeout(o, ms));
export async function devant(depots, port) {
  const sites = {}, { fauxSite } = await import("../app/src/tests/faux-site.mjs");
  for (const [nom, d] of Object.entries(depots)) { const { serveur } = fauxSite(d); await new Promise((o) => serveur.listen(0, "127.0.0.1", o)); sites[nom] = serveur.address().port; }
  const e = { site: "neuf", panne: "", lent: false, demandes: [], canaux: 0 };
  const s = http.createServer(async (q, r) => {
    const u = new URL(q.url, "http://x"), m = u.pathname.startsWith("/m/"), page = !u.pathname.startsWith("/api/") && !m, corps = []; for await (const x of q) corps.push(x);
    const note = { chemin: u.pathname, m, page, cc: q.headers["cache-control"] || "", dest: q.headers["sec-fetch-dest"], octets: 0 }; e.demandes.push(note);
    if (u.pathname === "/api/fenetre") return r.end('{"fenetre":true,"admin":false}');
    if (u.pathname === "/api/compte") return r.setHeader("content-type", "application/json"), r.end(JSON.stringify({ relie: true, pseudo: "Tom", serveurs: ["essai"], pcs }));
    if (u.pathname === "/api/compte/entrer") return r.setHeader("content-type", "application/json"), r.end('{"ok":true}');
    if (m && e.panne === "404") { r.statusCode = 404; return r.end(); }
    if (m && e.panne === "500") { r.statusCode = 500; return r.end(); }
    if (m && e.panne === "coupe") return q.socket.destroy();
    if (m && e.panne === "pend") return;
    const a = await fetch("http://127.0.0.1:" + sites[e.site] + q.url, { method: q.method, headers: { cookie: q.headers.cookie || "", "cache-control": q.headers["cache-control"] || "" }, body: corps.length ? Buffer.concat(corps) : undefined });
    let b = Buffer.from(await a.arrayBuffer()); if (m && e.panne === "faux") b = Buffer.from("/* autre */");
    const h = {}; for (const [k, v] of a.headers) if (!/^(content-length|transfer-encoding|connection|date|keep-alive|strict-transport-security)$/.test(k)) h[k] = v;
    if (/html|javascript|css|json/.test(h["content-type"] || "")) { b = brotliCompressSync(b, { params: { [constants.BROTLI_PARAM_QUALITY]: 4 } }); h["content-encoding"] = "br"; }
    if (page) h["cache-control"] = "no-cache";   // comme rouverte plus de 5 min après
    note.octets = b.length; note.statut = a.status;
    if (e.lent) await dormir(400);
    r.writeHead(a.status, h);
    if (e.lent) for (let i = 0; i < b.length; i += 5000) { r.write(b.subarray(i, i + 5000)); await dormir(100); }
    r.end(e.lent ? undefined : b);
  });
  s.on("upgrade", (q, k) => { e.canaux++; k.on("error", () => {});
    k.write("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + createHash("sha1").update(q.headers["sec-websocket-key"] + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").digest("base64") + "\r\n\r\n");
    const t = Buffer.from(JSON.stringify({ t: "pcs", pcs })), l = Buffer.alloc(4); l[0] = 0x81; l[1] = 126; l.writeUInt16BE(t.length, 2); k.write(Buffer.concat([l, t])); });
  await new Promise((o) => s.listen(port, "127.0.0.1", o));
  return e;
}
