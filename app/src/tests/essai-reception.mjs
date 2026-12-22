// Faux Worker pour essai-reception.cs : sert /objet/<sha256> (gzip) d'après un dossier
// d'objets, et /publiee d'après publiee.json s'il y est. Les objets dont le nom commence par « lent » sont envoyés par petits bouts, lentement,
// pour qu'une annulation tombe en plein téléchargement.
// Usage : node essai-reception.mjs <port> <dossier des objets>
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import zlib from "node:zlib";

const [port, dossier] = process.argv.slice(2);
// Relu à chaque requête : l'essai change la liste entre deux étapes.
const lents = () => new Set(fs.existsSync(path.join(dossier, "lents.txt")) ? fs.readFileSync(path.join(dossier, "lents.txt"), "utf8").split(/\s+/).filter(Boolean) : []);
http.createServer((req, res) => {
  const publiee = path.join(dossier, "publiee.json");
  if (req.url === "/publiee" && fs.existsSync(publiee)) { res.writeHead(200, { "content-type": "application/json" }); res.end(fs.readFileSync(publiee)); return; }
  const m = /^\/objet\/([0-9a-f]{64})$/.exec(req.url);
  const f = m && path.join(dossier, m[1]);
  if (!f || !fs.existsSync(f)) { res.writeHead(404); res.end(); return; }
  const gz = zlib.gzipSync(fs.readFileSync(f));
  res.writeHead(200, { "content-type": "application/octet-stream" });
  if (!lents().has(m[1])) { res.end(gz); return; }
  let i = 0;
  const t = setInterval(() => {
    if (res.destroyed || i >= gz.length) { clearInterval(t); res.end(); return; }
    res.write(gz.subarray(i, i + 4096)); i += 4096;
  }, 200);
  req.on("close", () => clearInterval(t));
}).listen(Number(port), "127.0.0.1", () => console.log("prêt"));
