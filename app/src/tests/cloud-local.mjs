// Le vrai Worker et le vrai site ensemble, sur ce PC seulement, pour essayer l'appli compilée en entier (Windows compris).
// npm i miniflare@4 dans un dossier à part, puis : node cloud-local.mjs <dépôt> <dossier de miniflare> <port du site>
// Le cloud de l'appli est au port suivant : http://127.0.0.1:<port + 1>, code admin « admin-essai », serveur « essai »,
// code d'accès ABCD-EFGH-JKMN. Cloudex.exe --site-essai=<port du site> montre ce site. Tout est en mémoire.
// Un zip en dernier argument : celui que donne POST /telecharger. FENETRE vaut toujours true ici.
// http://127.0.0.1:<port + 3>/couper et /retablir : le cloud et le site ne répondent plus, sans rien perdre.
import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
import http from "node:http";
import https from "node:https";
import { join, resolve } from "node:path";

const [depot, outils, port] = [resolve(process.argv[2]), resolve(process.argv[3]), +process.argv[4]];
const { Miniflare } = createRequire(join(outils, "x.js"))("miniflare");
const site = join(depot, "site"), jeu = join(depot, "app/src/worker"), CLE = "cle-du-site-locale", hote = "127.0.0.1:" + port;
const type = (f) => (f.endsWith(".js") ? "ESModule" : f.endsWith(".wasm") ? "CompiledWasm" : /\.(html|json|txt)$/.test(f) ? "Text" : "Data");
function modules(dossier, tete) {
  const vus = new Map();
  (function lire(f) {
    if (vus.has(f)) return;
    const texte = ["ESModule", "Text"].includes(type(f));
    let contents = readFileSync(join(dossier, f), texte ? "utf8" : undefined);
    if (dossier === site && f === "worker.js") contents = contents.replace(/^const FENETRE = .*$/m, "const FENETRE = true;");
    vus.set(f, { type: type(f), path: join(dossier, f), contents });
    if (type(f) === "ESModule") for (const m of contents.matchAll(/^import\b[^"']*["']\.\/([^"']+)["']/gm)) lire(m[1]);
  })(tete);
  return [...vus.values()];
}
const commun = { compatibilityDate: "2026-06-01" };
const mf = new Miniflare({ https: true, host: "127.0.0.1", port: port + 2, workers: [
  { ...commun, name: "aiguille", modules: true, serviceBindings: { SITE: "site", JEU: "jeu", COMPTES: "comptes" },
    script: `export default { fetch(q, env) { const u = new URL(q.url); return (u.port === "${port + 1}" ? (u.pathname.startsWith("/compte/") ? env.COMPTES : env.JEU) : env.SITE).fetch(q); } }` },
  { ...commun, name: "site", modulesRoot: site, modules: modules(site, "worker.js"), serviceBindings: { JEU: "jeu" }, r2Buckets: { SEAU: "site" },
    bindings: { CLE_SITE: CLE, SITE: hote, DOMAINE: "exemple.fr", CODE_INVITATION: "x", EXEMPLE: "" } },
  { ...commun, name: "comptes", modulesRoot: jeu, modules: modules(jeu, "mcp.js"), compatibilityFlags: ["nodejs_compat"], r2Buckets: { SEAU: "jeu" }, serviceBindings: { JEU: "jeu" },
    durableObjects: { COORD: { className: "Coordinateur", scriptName: "jeu" }, GARDIEN: { className: "Gardien", useSQLite: true } }, bindings: { POIVRE: "poivre-essai" } },
  { ...commun, name: "jeu", modulesRoot: jeu, modules: modules(jeu, "survie-gifi.js"), compatibilityFlags: ["nodejs_compat"], r2Buckets: { SEAU: "jeu" },
    durableObjects: { COORD: { className: "Coordinateur", useSQLite: true } },
    bindings: { CLE_SITE: CLE, ADMIN: "admin-essai", DOMAINE: "exemple.fr", ZONE_DNS: "z", SITE: "https://" + hote } } ] });
await mf.ready;
await (await mf.getR2Bucket("SEAU", "jeu")).put("registre/serveurs.json", JSON.stringify({ supprimes: {}, serveurs: { essai: { nom: "Essai", code: "ABCD-EFGH-JKMN", adresses: {} } } }));
if (process.argv[5]) await (await mf.getR2Bucket("SEAU", "site")).put("Cloudex.zip", readFileSync(resolve(process.argv[5])));

let coupe = false;
const prises = new Set();
http.createServer((q, r) => {
  if (q.url === "/couper") { coupe = true; for (const p of prises) p.destroy(); } else if (q.url === "/retablir") coupe = false;
  r.end(coupe ? "coupé" : "en marche");
}).listen(port + 3, "127.0.0.1");

// Le site refuse le http et vérifie l'origine en https : ce relais les lui présente comme en ligne.
for (const p of [port, port + 1]) {
  const vers = (q) => ({ host: "127.0.0.1", port: port + 2, path: q.url, method: q.method, rejectUnauthorized: false, agent: false,
    headers: { ...q.headers, host: "127.0.0.1:" + p, ...(q.headers.origin ? { origin: q.headers.origin.replace("http://", "https://") } : {}) } });
  const s = http.createServer((q, r) => { const v = https.request(vers(q), (a) => { r.writeHead(a.statusCode, a.headers); a.pipe(r); });
    v.on("error", (e) => { if (!r.headersSent) r.writeHead(502); r.end(e.message); }); q.pipe(v); });
  s.on("upgrade", (q, prise, debut) => { const v = https.request(vers(q));
    v.on("upgrade", (a, autre, reste) => { prise.write("HTTP/1.1 101 Switching Protocols\r\n" + Object.entries(a.headers).map(([k, x]) => k + ": " + x + "\r\n").join("") + "\r\n");
      if (reste.length) prise.write(reste); if (debut.length) autre.write(debut); autre.pipe(prise).pipe(autre); autre.on("error", () => prise.destroy()); prise.on("error", () => autre.destroy()); });
    v.on("response", (a) => { prise.end("HTTP/1.1 " + a.statusCode + " Refus\r\n\r\n"); }); v.on("error", () => prise.destroy()); v.end(); });
  s.on("connection", (c) => { if (coupe) return c.destroy(); prises.add(c); c.on("close", () => prises.delete(c)); });
  s.listen(p, "127.0.0.1");
}
console.log("site http://" + hote + "/essai   cloud http://127.0.0.1:" + (port + 1));
