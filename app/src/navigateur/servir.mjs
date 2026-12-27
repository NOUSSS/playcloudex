// Sert app/ui à un navigateur ordinaire, avec l'hôte factice à la place du C# :
// node app/src/navigateur/servir.mjs [port], puis http://localhost:8137/ (?vide : premier lancement).
// ?origineSite=http://localhost:8138 : voir relais-site.mjs.
import { createServer } from "node:http";
import { readFile } from "node:fs/promises";
import { join, dirname, extname, normalize } from "node:path";
import { fileURLToPath } from "node:url";

const ici = dirname(fileURLToPath(import.meta.url));
const ui = join(ici, "..", "..", "ui");
const port = Number(process.argv[2] ?? 8137);   // 0 : un port libre
const types = { ".html": "text/html; charset=utf-8", ".png": "image/png", ".svg": "image/svg+xml", ".js": "text/javascript; charset=utf-8" };

createServer(async (req, res) => {
  const chemin = decodeURIComponent(new URL(req.url, "http://x").pathname);
  try {
    if (chemin === "/hote-factice.js") {
      res.writeHead(200, { "content-type": types[".js"] });
      return res.end(await readFile(join(ici, "hote-factice.js")));
    }
    const fichier = normalize(join(ui, chemin === "/" ? "index.html" : chemin));
    if (!fichier.startsWith(ui)) throw new Error("hors de app/ui");
    let corps = await readFile(fichier);
    if (extname(fichier) === ".html")
      corps = corps.toString("utf8").replace("<head>", '<head>\n<script src="/hote-factice.js"></script>');
    res.writeHead(200, { "content-type": types[extname(fichier)] || "application/octet-stream" });
    res.end(corps);
  } catch {
    res.writeHead(404); res.end("introuvable");
  }
}).listen(port, function () { console.log("Interface de Cloudex : http://localhost:" + this.address().port + "/"); });
