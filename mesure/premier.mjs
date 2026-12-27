// node premier.mjs <dépôt> <dossier du PC> <étiquette> <captures> <n…> : la vraie appli héberge un monde de n fichiers que le cloud n'a pas.
import fs from "node:fs"; import path from "node:path"; import { spawn, execFileSync } from "node:child_process"; import { pathToFileURL } from "node:url";
import { randomBytes, createHash } from "node:crypto"; import { gunzipSync } from "node:zlib";
const [depot, pc, nom, captures, ...ns] = process.argv.slice(2), dormir = (ms) => new Promise((r) => setTimeout(r, ms)), sha = (o) => createHash("sha256").update(o).digest("hex");
const tests = path.join(depot, "app/src/tests"), lien = (f) => pathToFileURL(f).href;
let port = 21000;
async function page(vue, corps) {
  const c = (await (await fetch("http://127.0.0.1:" + vue + "/json")).json()).find((x) => x.type === "page" && x.url.startsWith("https://appli"));
  const ws = new WebSocket(c.webSocketDebuggerUrl); await new Promise((r, x) => { ws.onopen = r; ws.onerror = x; });
  const appel = (method, params) => new Promise((r) => { ws.onmessage = (m) => r(JSON.parse(m.data).result); ws.send(JSON.stringify({ id: 1, method, params })); });
  try { return await corps(appel); } finally { ws.close(); }
}
for (const n of ns.map(Number)) {
  const pw = port++, vue = port++, url = "http://127.0.0.1:" + pw;
  const worker = spawn("node", ["--import", lien(tests + "/wasm-loader.mjs"), tests + "/worker-local.mjs", pw, lien(depot + "/app/src/worker/cloudex-serveurs.js")], { stdio: ["ignore", "pipe", "inherit"] });
  await new Promise((r) => worker.stdout.once("data", r));
  for (const d of ["app/serveurs", "serveurs", "sauvegardes"]) fs.rmSync(path.join(pc, d), { recursive: true, force: true });
  fs.rmSync(pc + "/app/journal-appli.txt", { force: true });
  fs.mkdirSync(pc + "/app/serveurs/essai", { recursive: true });
  fs.writeFileSync(pc + "/app/connexion.txt", "url=" + url + "\r\n"); fs.writeFileSync(pc + "/app/serveurs/essai/confiance.txt", url);
  fs.writeFileSync(pc + "/app/moi.json", JSON.stringify({ pseudo: "Essai" }));
  fs.writeFileSync(pc + "/app/serveurs.json", JSON.stringify({ dernier: "essai", serveurs: [{ id: "essai", nom: "Essai", code: "ESSAI", jeu: "minecraft", adresses: {} }] }));
  const hashes = [];
  for (const d of ["region", "entities", "poi"]) fs.mkdirSync(pc + "/serveurs/essai/world/" + d, { recursive: true });
  for (let i = 0; i < n; i++) { const o = randomBytes(8192); hashes.push(sha(o)); fs.writeFileSync(pc + "/serveurs/essai/world/" + (i ? ["region", "entities", "poi"][i % 3] + "/r." + i + ".0.mca" : "level.dat"), o); }
  for (let fois = 1; fois <= (nom === "avant" && n === 1000 ? 2 : 1); fois++) {   // relancer change-t-il quelque chose ?
    const journal = () => { try { return fs.readFileSync(pc + "/app/journal-appli.txt", "utf8"); } catch { return ""; } }, deja = journal().length, t0 = Date.now();
    const p = spawn(pc + "/Cloudex.exe", ["--serveur=essai", "--auto", "--sans-adresse", "--interface=locale", "--port-vue=" + vue], { cwd: pc, stdio: "ignore" });
    let fin = null, ecran = "";
    while (!fin && Date.now() - t0 < 100000) { await dormir(250);
      if (/Serveur envoyé au cloud/.test(journal().slice(deja))) fin = "ENVOYÉ";
      else { ecran = await page(vue, async (a) => (await a("Runtime.evaluate", { returnByValue: true, expression: "document.getElementById('detail').textContent" })).result.value).catch(() => ""); if (/échoué/.test(ecran)) fin = "ÉCHEC"; } }
    const duree = ((Date.now() - t0) / 1000).toFixed(1);
    if (fin !== "ENVOYÉ") await page(vue, async (a) => { await dormir(1200); fs.writeFileSync(captures + "/" + nom + "-" + n + ".png", Buffer.from((await a("Page.captureScreenshot", { format: "png" })).data, "base64")); }).catch((e) => console.log("capture ratée", e.message));
    try { execFileSync("taskkill", ["/T", "/F", "/PID", p.pid], { stdio: "ignore" }); } catch { } await dormir(1500);
    const c = await (await fetch(url + "/essai/compte")).json(); let bons = 0;
    for (const h of hashes) { const r = await fetch(url + "/objet/" + h); const b = Buffer.from(await r.arrayBuffer()); if (r.ok) { try { if (sha(gunzipSync(b)) === h) bons++; } catch { if (sha(b) === h) bons++; } } }
    console.log(nom + ", " + n + " fichiers, essai " + fois + " : " + (fin || "RIEN en 100 s") + " en " + duree + " s ; objets reçus " + c.entiers + ", relus identiques " + bons + "/" + n + ", plus longue erreur du Worker " + c.refusMax + " octets" + (fin === "ENVOYÉ" ? "" : "\n   à l'écran : " + ecran));
    if (fin !== "ENVOYÉ" || n === 1000) console.log(journal().slice(deja).trim().split("\n").slice(-6).map((l) => "   journal : " + l.trim()).join("\n"));
  }
  worker.kill();
}
process.exit(0);
