// Sert l'interface de Cloudex (app/ui) à un navigateur ordinaire, avec l'hôte factice
// (hote-factice.js) à la place du C#. Usage : node app/src/navigateur/servir.mjs [port]
// puis http://localhost:8137/ (?vide : écran du premier lancement) ; /refonte/ : pistes de refonte.
import { createServer } from "node:http";
import { readFile } from "node:fs/promises";
import { join, dirname, extname, normalize } from "node:path";
import { fileURLToPath } from "node:url";

const ici = dirname(fileURLToPath(import.meta.url));
const ui = join(ici, "..", "..", "ui");
const port = Number(process.argv[2]) || 8137;
const types = { ".html": "text/html; charset=utf-8", ".png": "image/png", ".js": "text/javascript; charset=utf-8" };

createServer(async (req, res) => {
  const chemin = decodeURIComponent(new URL(req.url, "http://x").pathname);
  try {
    if (chemin === "/hote-factice.js") {
      res.writeHead(200, { "content-type": types[".js"] });
      return res.end(await readFile(join(ici, "hote-factice.js")));
    }
    // Pistes de refonte (prototype cliquable, aucun hôte) : /refonte/
    if (chemin === "/refonte" || chemin === "/refonte/") {
      res.writeHead(200, { "content-type": types[".html"] });
      return res.end(await readFile(join(ici, "refonte", "index.html")));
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
}).listen(port, () => console.log("Interface de Cloudex : http://localhost:" + port + "/"));
