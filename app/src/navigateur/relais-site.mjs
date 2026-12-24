// Relais local du site, pour essayer la page d'un serveur dans l'appli (tout en un) hors de
// l'appli : node app/src/navigateur/relais-site.mjs (port 8138), puis servir.mjs et
// http://localhost:8137/?origineSite=http://localhost:8138. Il sert site/serveur.html du dépôt (qui
// attend alors l'appli sur http://localhost:8137 au lieu de https://appli.survie), relaie le reste
// au vrai site, et retire frame-ancestors. Les serveurs de l'hôte factice « palworld » et
// « creatif » montrent les vraies pages de lagon-palworld et petit-bois. /utilitaire : site/utilitaire.html du dépôt (et /utilitaire/palworld.json, palworld-carte.json, minecraft.json : site/utilitaire-*.json).
import { createServer } from "node:http";
import { readFileSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const page = join(dirname(fileURLToPath(import.meta.url)), "..", "..", "..", "site", "serveur.html");
const ALIAS = { palworld: "lagon-palworld", creatif: "petit-bois" };
// Le vrai site à relayer : SITE=https://cloudex.exemple.fr node relais-site.mjs
const SITE = (process.env.SITE || "").replace(/\/+$/, "");
if (!/^https:\/\/[a-z0-9.-]+$/.test(SITE)) { console.error("Donne l'adresse du site : SITE=https://cloudex.exemple.fr node relais-site.mjs"); process.exit(1); }
const lire = (f) => readFileSync(join(dirname(page), f), "utf8").replace("<!-- {{COMMUN}} -->", () => readFileSync(join(dirname(page), "commun.html"), "utf8"));
createServer(async (req, res) => {
  try {
    const donnees = { "/utilitaire/palworld.json": "utilitaire-palworld.json", "/utilitaire/palworld-carte.json": "utilitaire-palworld-carte.json", "/utilitaire/minecraft.json": "utilitaire-minecraft.json" }[req.url];
    if (donnees) {
      res.writeHead(200, { "content-type": "application/json; charset=utf-8" });
      return res.end(readFileSync(join(dirname(page), donnees)));
    }
    if (/^\/utilitaire(\?|$)/.test(req.url)) {
      res.writeHead(200, { "content-type": "text/html; charset=utf-8" });
      return res.end(lire("utilitaire.html"));
    }
    // Icônes de la boussole du jeu (repères de la carte de l'Utilitaire) : tant que le site en ligne ne les
    // relaie pas, on les prend directement chez paldb.
    const boussole = req.url.match(/^\/api\/ui-palworld\?sorte=(boussole|ennemi|atelier)&n=([A-Za-z0-9_]+)$/);
    if (boussole) {
      const r = await fetch("https://cdn.paldb.cc/image/Pal/Texture/" + { boussole: "UI/InGame/T_icon_compass_", ennemi: "UI/InGame/T_icon_enemy_", atelier: "BuildObject/PNG/T_icon_buildObject_" }[boussole[1]] + boussole[2] + ".webp");
      res.writeHead(r.status, { "content-type": "image/webp" });
      return res.end(Buffer.from(await r.arrayBuffer()));
    }
    const url = req.url.replace(/^\/(palworld|creatif)(?=[/?]|$)/, (x, id) => "/" + ALIAS[id])
      .replace(/([?&]id=)(palworld|creatif)\b/, (x, a, id) => a + ALIAS[id]);
    const r = await fetch(SITE + url, { headers: { "user-agent": "essai-local" } });
    const h = {};
    r.headers.forEach((v, k) => { if (!["content-encoding", "content-length", "transfer-encoding", "strict-transport-security"].includes(k)) h[k] = v; });
    if (h["content-security-policy"]) h["content-security-policy"] = h["content-security-policy"].replace(/frame-ancestors [^;]+/, "frame-ancestors http://localhost:8137");
    let corps = Buffer.from(await r.arrayBuffer());
    const m = url.match(/^\/([a-z0-9-]+)\/?(\?.*)?$/);
    if (m && (h["content-type"] || "").startsWith("text/html"))
      corps = Buffer.from(lire("serveur.html")
        .replace('<meta name="cloudex-serveur" content="">', '<meta name="cloudex-serveur" content="' + m[1] + '">')
        .replace('const ORIGINE_APPLI = "https://appli.survie"', 'const ORIGINE_APPLI = "http://localhost:8137"'));
    res.writeHead(r.status, h); res.end(corps);
  } catch (e) { res.writeHead(502); res.end(String(e)); }
}).listen(8138, () => console.log("Relais du site : http://localhost:8138/"));
