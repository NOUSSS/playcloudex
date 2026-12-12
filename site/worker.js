// Worker « cloudex-site » : sert la landing page de Cloudex (https://cloudex.exemple.com),
// donne Cloudex.zip à qui entre le code d'invitation, et montre chaque serveur sur sa page
// (/<id> : tableau de bord public, routes /api/…).
//   SEAU            : bucket R2 « cloudex-site », qui ne contient que Cloudex.zip.
//   CODE_INVITATION : secret, le code que l'admin donne à ses amis (site\code-invitation.txt).
//   LIMITE          : limite d'essais par adresse IP (10 par minute).
//   JEU             : liaison de service vers le Worker « survie-gifi » (les serveurs). Le site n'y
//                     appelle que ses routes publiques (/public/…, GET, sans clé).
//   LIMITE_TABLEAU  : limite d'appels à /api/ par adresse IP (120 par minute).
// Déploiement : site\deployer.ps1.
import page from "./index.html";
import pageServeur from "./serveur.html";
import apercu from "./apercu.jpg"; // image des liens partagés (og:image), première vue du site en 1200 × 630

const CSP = [
  "default-src 'self'",
  "script-src 'unsafe-inline'",
  "style-src 'unsafe-inline' https://fonts.googleapis.com",
  "font-src https://fonts.gstatic.com",
  "img-src 'self' data:",
  "connect-src 'self'",
  "base-uri 'none'",
  "form-action 'self'",
  "frame-ancestors 'none'",
].join("; ");

// Page d'un serveur : têtes des joueurs Minecraft chez mc-heads.net (d'après leur uuid).
const CSP_SERVEUR = CSP.replace("img-src 'self' data:", "img-src 'self' data: https://mc-heads.net");

const ENTETES_PAGE = {
  "Content-Type": "text/html; charset=utf-8",
  "Cache-Control": "public, max-age=300",
  "Content-Security-Policy": CSP,
  "X-Content-Type-Options": "nosniff",
  "Referrer-Policy": "strict-origin-when-cross-origin",
};

function json(objet, statut) {
  return new Response(JSON.stringify(objet), {
    status: statut,
    headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" },
  });
}

// Le code s'écrit comme on veut : minuscules, tirets ou espaces n'y changent rien.
const normaliser = (s) => String(s || "").toUpperCase().replace(/[^0-9A-Z]/g, "");

// Comparaison à temps constant (sur les empreintes, pour ne pas dépendre des longueurs).
async function egal(a, b) {
  const enc = new TextEncoder();
  const [ha, hb] = await Promise.all([a, b].map((s) => crypto.subtle.digest("SHA-256", enc.encode(s))));
  return crypto.subtle.timingSafeEqual(ha, hb);
}

async function telecharger(req, env) {
  if (req.method !== "POST") return json({ erreur: "methode" }, 405);
  if (env.LIMITE) {
    const { success } = await env.LIMITE.limit({ key: req.headers.get("CF-Connecting-IP") || "inconnue" });
    if (!success) return json({ erreur: "trop" }, 429);
  }
  let code = "";
  try { code = (await req.json()).code; } catch {}
  const attendu = normaliser(env.CODE_INVITATION);
  if (!attendu || !(await egal(normaliser(code), attendu))) return json({ erreur: "code" }, 403);
  const zip = await env.SEAU.get("Cloudex.zip");
  if (!zip) return json({ erreur: "absent" }, 503);
  return new Response(zip.body, {
    headers: {
      "Content-Type": "application/zip",
      "Content-Disposition": 'attachment; filename="Cloudex.zip"',
      "Content-Length": String(zip.size),
      "Cache-Control": "no-store",
    },
  });
}

// ------------------------------------------------------------------ page d'un serveur
//
// https://cloudex.exemple.com/<id> : tableau de bord public d'un serveur (serveur.html), sans code.
// La page lit /api/serveur?id= et /api/joueurs?id=, que ce Worker passe tels quels aux routes
// publiques du Worker des serveurs (/public/…, lecture seule, rien de secret : voir survie-gifi.js).
// Les adresses <id>.exemple.com ne peuvent pas porter la page : ce sont des CNAME non proxifiés
// vers le relais ou playit, qui servent au jeu.

const ID = /^[a-z0-9-]{1,40}$/;
const PAGES_RESERVEES = new Set(["telecharger", "api", "apercu.jpg", "index.html"]);

async function api(req, env, url) {
  if (req.method !== "GET") return json({ erreur: "methode" }, 405);
  if (!env.JEU) return json({ erreur: "indisponible" }, 503);
  if (env.LIMITE_TABLEAU) {
    const { success } = await env.LIMITE_TABLEAU.limit({ key: req.headers.get("CF-Connecting-IP") || "inconnue" });
    if (!success) return json({ erreur: "trop" }, 429);
  }
  const route = { "/api/serveur": "/public/serveur", "/api/joueurs": "/public/joueurs" }[url.pathname];
  const id = url.searchParams.get("id") || "";
  if (!route) return json({ erreur: "route" }, 404);
  if (!ID.test(id)) return json({ erreur: "absent" }, 404);
  try {
    const r = await env.JEU.fetch(new Request("https://survie-gifi" + route + "?id=" + id));
    return new Response(r.body, { status: r.status, headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" } });
  } catch (e) {
    return json({ erreur: "serveurs" }, 502);
  }
}

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    if (url.pathname === "/telecharger") return telecharger(req, env);
    if (url.pathname.startsWith("/api/")) return api(req, env, url);
    if (req.method !== "GET" && req.method !== "HEAD") return new Response(null, { status: 405 });
    if (url.pathname === "/") return new Response(req.method === "HEAD" ? null : page, { headers: ENTETES_PAGE });
    if (url.pathname === "/apercu.jpg") {
      return new Response(req.method === "HEAD" ? null : apercu, {
        headers: { "Content-Type": "image/jpeg", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" },
      });
    }
    if (url.pathname === "/index.html") return Response.redirect(url.origin + "/", 301);
    const id = url.pathname.slice(1).replace(/\/$/, "");
    if (ID.test(id) && !PAGES_RESERVEES.has(id))
      return new Response(req.method === "HEAD" ? null : pageServeur, { headers: { ...ENTETES_PAGE, "Content-Security-Policy": CSP_SERVEUR, "X-Robots-Tag": "noindex" } });
    return new Response("Page introuvable.", { status: 404, headers: { "Content-Type": "text/plain; charset=utf-8" } });
  },
};
