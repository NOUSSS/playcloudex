// Relais local du site pour les prototypes (port 8138) : retire frame-ancestors, sert site/serveur.html du dépôt
// et y injecte integre/page.js. Usage : node app/src/navigateur/integre/relais-site.mjs (chemins à adapter).
// Relaie cloudex.exemple.com sur localhost:8138 en retirant frame-ancestors (pour l'essai dans un iframe).
import { createServer } from "node:http";
createServer(async (req, res) => {
  try {
    const r = await fetch("https://cloudex.exemple.com" + req.url, { headers: { "user-agent": "essai-local" } });
    const h = {};
    r.headers.forEach((v, k) => { if (!["content-encoding","content-length","transfer-encoding","strict-transport-security"].includes(k)) h[k] = v; });
    if (h["content-security-policy"]) h["content-security-policy"] = h["content-security-policy"].replace("frame-ancestors 'none'", "frame-ancestors *").replace("connect-src 'self'", "connect-src 'self' https://assets.mcasset.cloud");
    let corps = Buffer.from(await r.arrayBuffer());
    const m = req.url.match(/^\/([a-z0-9-]+)\/?(\?.*)?$/);
    if (m && (h["content-type"]||"").startsWith("text/html")) {
      const fs = await import("node:fs");
      const local = fs.readFileSync("/home/user/cloudex/site/serveur.html", "utf8").replace('<meta name="cloudex-serveur" content="">', '<meta name="cloudex-serveur" content="' + m[1] + '">');
      const proto = fs.readFileSync("/home/user/cloudex/app/src/navigateur/integre/page.js", "utf8");
      corps = Buffer.from(local.replace("</head>", "<script>" + proto + "</script>\n</head>"));
    }
    res.writeHead(r.status, h); res.end(corps);
  } catch (e) { res.writeHead(502); res.end(String(e)); }
}).listen(8138, () => console.log("ok 8138"));
