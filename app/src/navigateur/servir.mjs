// Sert l'interface de Cloudex (app/ui) à un navigateur ordinaire, avec l'hôte factice
// (hote-factice.js) à la place du C#. Usage : node app/src/navigateur/servir.mjs [port]
// puis http://localhost:8137/ (?vide : écran du premier lancement) ; /refonte/ : pistes de refonte ;
// ?jeux=A|B|C|D : variantes pour reconnaître le jeu de chaque serveur ;
// ?origineSite=<url> : d'où vient la vue « Page » (le vrai site ne se laisse afficher que dans l'appli,
// il faut un relais local qui retire son frame-ancestors).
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
    // Prototype « reconnaître les jeux » : /?jeux=A|B|C|D (variantes.js habille la vraie interface).
    if (chemin === "/jeux/variantes.js") {
      res.writeHead(200, { "content-type": types[".js"] });
      return res.end(await readFile(join(ici, "jeux", "variantes.js")));
    }
    // Prototype « tout en un » : /?integre=v1|v2|v3 (la page du site porte les commandes de l'appli).
    if (chemin === "/integre/app.js") {
      res.writeHead(200, { "content-type": types[".js"] });
      return res.end(await readFile(join(ici, "integre", "app.js")));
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
      corps = corps.toString("utf8").replace("<head>", '<head>\n<script src="/hote-factice.js"></script>'
        + (new URL(req.url, "http://x").searchParams.get("jeux") ? '\n<script src="/jeux/variantes.js"></script>' : "")
        + (new URL(req.url, "http://x").searchParams.get("integre") ? '\n<script src="/integre/app.js"></script>' : ""));
    res.writeHead(200, { "content-type": types[extname(fichier)] || "application/octet-stream" });
    res.end(corps);
  } catch {
    res.writeHead(404); res.end("introuvable");
  }
}).listen(port, () => console.log("Interface de Cloudex : http://localhost:" + port + "/"));
