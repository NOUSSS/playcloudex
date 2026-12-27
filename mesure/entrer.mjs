// entrer.mjs <port> <secondes à rester> : un joueur qui réessaie sans arrêt et, comme le vrai jeu, abandonne après 30 s sans rien recevoir.
// Dit « demande », « abandon », « la », puis « trou <ms> » : plus long silence de l'heure du jeu une fois entré.
import { createRequire } from "node:module"; const r = createRequire(process.env.MODULES + "/"), mf = r("mineflayer"), net = r("node:net");
r("prismarine-registry")("26.1"); try { r("prismarine-chunk")(r("prismarine-registry")("26.1")); } catch {}
const port = +process.argv[2], reste = +process.argv[3]; let la = false, premiere = true;
const ouvert = () => new Promise((f) => { const s = net.connect(port, "127.0.0.1"); s.on("connect", () => { s.destroy(); f(true); }); s.on("error", () => f(false)); });
const essai = async () => { if (!(await ouvert())) return setTimeout(essai, 100);
  if (premiere) { premiere = false; console.log("demande"); }
  const b = mf.createBot({ host: "127.0.0.1", port, username: "Essai", version: "26.1", viewDistance: "tiny", checkTimeoutInterval: 600000 });
  let recu = Date.now(), fini = false, dernier = 0, trou = 0; b._client.on("connect", () => b._client.socket.on("data", () => { recu = Date.now(); }));
  const sortir = (m) => { if (fini || la) return; fini = true; clearInterval(g); console.log(m); try { b.end(); } catch {} setTimeout(essai, 1000); };
  const g = setInterval(() => { if (Date.now() - recu > 30000) sortir("abandon"); }, 500);
  b.on("error", () => sortir("erreur")); b.on("kicked", (x) => sortir("renvoye " + JSON.stringify(x).slice(0, 100))); b.on("end", () => sortir("coupe"));
  b._client.on("update_time", () => { const n = Date.now(); if (dernier) trou = Math.max(trou, n - dernier); dernier = n; });
  b.once("spawn", () => { la = true; clearInterval(g); console.log("la"); setInterval(() => { if (reste && Date.now() - dernier > trou) trou = Date.now() - dernier; }, 50); process.stdin.on("data", () => { console.log("trou " + trou); process.exit(0); }); if (!reste) setTimeout(() => process.exit(0), 300); }); };
console.log("pret"); essai();
