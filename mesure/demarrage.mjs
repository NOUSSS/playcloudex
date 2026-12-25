// node demarrage.mjs <dossier des outils> <dossier du PC> <étiquette> <fois> <apercu|site> : lancements de la vraie appli, temps lus dans la page par CDP.
import fs from "node:fs"; import path from "node:path"; import { spawn, execFileSync } from "node:child_process"; import { pathToFileURL } from "node:url";
const [t, pc, nom, fois, mode] = process.argv.slice(2), depot = path.resolve(import.meta.dirname, ".."), dormir = (ms) => new Promise((r) => setTimeout(r, ms)), alea = () => 21000 + (Math.random() * 9000 | 0);
let options = "--apercu", demandes = [], worker;
if (mode === "site") {
  const { fauxSite } = await import(pathToFileURL(depot + "/app/src/tests/faux-site.mjs")), { serveur } = fauxSite(depot), pw = alea(), ps = alea(), suite = serveur.listeners("request")[0]; serveur.removeAllListeners("request");
  serveur.on("request", (q, r) => { demandes.push([Date.now(), q.url]); if (q.url === "/api/fenetre") { r.writeHead(200, { "content-type": "application/json" }); return r.end('{"fenetre":true}'); } suite(q, r); }); serveur.listen(ps, "127.0.0.1");
  worker = spawn("node", ["--import", pathToFileURL(depot + "/app/src/tests/wasm-loader.mjs").href, depot + "/app/src/tests/worker-local.mjs", pw, pathToFileURL(depot + "/app/src/worker/cloudex-serveurs.js").href], { stdio: ["ignore", "pipe", "inherit"] }); await new Promise((r) => worker.stdout.once("data", r));
  fs.writeFileSync(pc + "/app/connexion.txt", "url=http://127.0.0.1:" + pw + "\r\n"); fs.writeFileSync(pc + "/app/serveurs.json", JSON.stringify({ dernier: "survie", serveurs: [{ id: "survie", nom: "Survie", code: "ESSAI", jeu: "minecraft", adresses: {} }] }));
  options = "--interface=site --site-essai=" + ps; }
const med = (v) => { v = v.filter((x) => x != null).sort((a, b) => a - b); return v.length ? Math.round(v[v.length >> 1]) + " [" + Math.round(v[0]) + "-" + Math.round(v.at(-1)) + "]" : "?"; }, tout = [];
for (let i = 0; i < +fois; i++) { demandes = []; const pv = alea(), l = JSON.parse(execFileSync(t + "/fenetre.exe", [pc + "/Cloudex.exe", ...options.split(" "), "--port-vue=" + pv], { timeout: 45000 }).toString("utf8")); let p = null;
  const debut = Date.now(); while (Date.now() - debut < 25000 && !p) { await dormir(300); try { const c = (await (await fetch("http://127.0.0.1:" + pv + "/json")).json()).find((x) => x.type === "page" && x.url.startsWith(mode === "site" ? "http://127" : "https://appli")); if (!c) continue; await dormir(2500);
      const ws = new WebSocket(c.webSocketDebuggerUrl); await new Promise((r, x) => { ws.onopen = r; ws.onerror = x; }); ws.send(JSON.stringify({ id: 1, method: "Runtime.evaluate", params: { returnByValue: true, expression: "JSON.stringify({o:performance.timeOrigin,n:performance.getEntriesByType('navigation')[0].toJSON(),p:performance.getEntriesByType('paint').map(e=>[e.name,e.startTime]),r:performance.getEntriesByType('resource').length})" } }));
      p = JSON.parse(await new Promise((r) => { ws.onmessage = (m) => r(JSON.parse(m.data).result.result.value); })); ws.close(); } catch { } }
  const o = p ? p.o - l.t0 : null, fcp = p && p.p.find((x) => x[0] === "first-contentful-paint"), f = demandes.find((d) => d[1] === "/api/fenetre");
  tout.push({ fenetre: l.fenetre, webview: l.webview, question: f ? f[0] - l.t0 : null, navigation: o, peinte: fcp ? o + fcp[1] : null, chargee: p ? o + p.n.loadEventEnd : null }); if (process.env.DETAIL) console.log(JSON.stringify(tout.at(-1)), l.titre, l.cpu, "ms cpu", p && p.r, demandes.length);
  try { execFileSync("taskkill", ["/T", "/F", "/PID", l.pid], { stdio: "ignore" }); } catch { } await dormir(1500); }
console.log(nom.padEnd(26), Object.keys(tout[0]).map((k) => k + " " + med(tout.map((x) => x[k]))).join(" ; ")); if (worker) worker.kill(); process.exit(0);
