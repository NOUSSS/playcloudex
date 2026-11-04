// Worker « cloudex-site » : sert la landing page de Cloudex (https://cloudex.exemple.com)
// et donne Cloudex.zip à qui entre le code d'invitation.
//   SEAU            : bucket R2 « cloudex-site », qui ne contient que Cloudex.zip.
//   CODE_INVITATION : secret, le code que l'admin donne à ses amis (site\code-invitation.txt).
//   LIMITE          : limite d'essais par adresse IP (10 par minute).
// Déploiement : site\deployer.ps1.
import page from "./index.html";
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

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    if (url.pathname === "/telecharger") return telecharger(req, env);
    if (req.method !== "GET" && req.method !== "HEAD") return new Response(null, { status: 405 });
    if (url.pathname === "/") return new Response(req.method === "HEAD" ? null : page, { headers: ENTETES_PAGE });
    if (url.pathname === "/apercu.jpg") {
      return new Response(req.method === "HEAD" ? null : apercu, {
        headers: { "Content-Type": "image/jpeg", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" },
      });
    }
    if (url.pathname === "/index.html") return Response.redirect(url.origin + "/", 301);
    return new Response("Page introuvable.", { status: 404, headers: { "Content-Type": "text/plain; charset=utf-8" } });
  },
};
