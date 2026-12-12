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
import { dessinerVignette, etatVignette } from "./vignette.js"; // image des liens partagés d'un serveur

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

// Page d'un serveur : têtes et corps des joueurs Minecraft chez mc-heads.net (d'après leur uuid),
// icônes des objets et noms français (fr_fr.json) chez assets.mcasset.cloud, d'après la version du monde.
const MCASSET = "https://assets.mcasset.cloud";
const CSP_SERVEUR = CSP.replace("img-src 'self' data:", "img-src 'self' data: https://mc-heads.net " + MCASSET)
  .replace("connect-src 'self'", "connect-src 'self' " + MCASSET);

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

// La page est aussi servie à l'adresse du serveur (petit-bois.exemple.com…) : ces noms visent le
// VPS du relais, où Caddy (/etc/caddy/Caddyfile) passe chaque requête au site avec l'en-tête
// X-Cloudex-Hote. Il n'est cru que venant du VPS ; le site demande au Worker des serveurs à quel
// serveur ce nom appartient (/public/domaine), et Caddy aussi, avant de faire un certificat.
// IPv4 et IPv6 : Caddy joint Cloudflare en IPv6 quand il le peut.
const VPS_RELAIS = ["203.0.113.10", "2001:db8:10::10"];
const ID = /^[a-z0-9-]{1,40}$/;

// Adresse du visiteur : celle que donne Caddy quand la requête vient du VPS.
function ipVisiteur(req) {
  const ip = req.headers.get("CF-Connecting-IP") || "inconnue";
  const relayee = VPS_RELAIS.includes(ip) && (req.headers.get("X-Forwarded-For") || "").split(",")[0].trim();
  return relayee || ip;
}
function hoteRelaye(req) {
  const h = (req.headers.get("X-Cloudex-Hote") || "").toLowerCase();
  return h && VPS_RELAIS.includes(req.headers.get("CF-Connecting-IP") || "") && /^[a-z0-9.-]{1,120}$/.test(h) ? h : null;
}
// La page d'un serveur, avec son identifiant (lu par le script de la page) et l'aperçu de son lien
// (Discord, WhatsApp… ne lancent pas le script de la page : titre, description, image et couleur
// sont écrits ici dans le HTML, d'après la vue publique du serveur). Toujours hors des moteurs de
// recherche (noindex).
const COULEURS_CLE = ["#f0682a", "#4a8af0", "#2d9b5a", "#f2c12e", "#e8659b", "#9b7cf0", "#2fb3b3"];   // couleurCle de la page
const couleurCle = (id) => COULEURS_CLE[id === "principal" ? 0 : [...id].reduce((s, c) => (s * 31 + c.charCodeAt(0)) >>> 0, 7) % COULEURS_CLE.length];
const echapper = (t) => String(t).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
const pluriel = (n, mot) => n + " " + mot + (n > 1 ? "s" : "");

async function vueServeur(env, id) {
  try {
    const r = await env.JEU.fetch(new Request("https://survie-gifi/public/serveur?id=" + id));
    return r.ok ? await r.json() : null;
  } catch (e) {
    return null;
  }
}
// Empreinte de ce que montre la vignette : son adresse change avec, pour que Discord la redemande.
async function empreinte(etat) {
  const o = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(JSON.stringify(etat))));
  return [...o.slice(0, 6)].map((b) => b.toString(16).padStart(2, "0")).join("");
}
function description(s) {
  const h = s.hebergeur, sotf = s.jeu === "sotf";
  let texte;
  if (!h) texte = (sotf ? "Libre : personne n’héberge la partie." : "Libre : personne n’héberge le serveur.") + " Lance-le depuis l’appli Cloudex.";
  else if (h.etat !== "enligne") texte = h.pseudo.replace(/^\./, "") + " a la clé : " + (sotf ? "la partie démarre." : "le serveur démarre.");
  else if (sotf) texte = h.pseudo + " héberge la partie.";
  else {
    const j = (h.joueurs || []).map((x) => x.replace(/^\./, ""));
    texte = h.pseudo.replace(/^\./, "") + " héberge le serveur. " + (j.length ? pluriel(j.length, "joueur") + " en ligne : " + j.slice(0, 12).join(", ") + (j.length > 12 ? "…" : "") + "." : "Personne en jeu pour l’instant.");
  }
  if (!sotf && s.adresses && s.adresses.java) texte += " Adresse : " + s.adresses.java;
  return texte;
}
async function pageDe(id, s, origine, chemin) {
  let html = pageServeur.replace('<meta name="cloudex-serveur" content="">', '<meta name="cloudex-serveur" content="' + id + '">');
  if (!s) return html;
  const nom = s.nom || id, desc = description(s), cle = couleurCle(id);
  const image = origine + "/apercu/" + id + ".png?v=" + (await empreinte(etatVignette(s)));
  const balises = [
    '<meta name="description" content="' + echapper(desc) + '">',
    '<meta property="og:type" content="website">',
    '<meta property="og:site_name" content="Cloudex">',
    '<meta property="og:locale" content="fr_FR">',
    '<meta property="og:title" content="' + echapper(nom) + '">',
    '<meta property="og:description" content="' + echapper(desc) + '">',
    '<meta property="og:url" content="' + echapper(origine + chemin) + '">',
    '<meta property="og:image" content="' + echapper(image) + '">',
    '<meta property="og:image:type" content="image/png">',
    '<meta property="og:image:width" content="1200">',
    '<meta property="og:image:height" content="630">',
    '<meta property="og:image:alt" content="' + echapper(nom + " sur Cloudex : " + desc) + '">',
    '<meta name="twitter:card" content="summary_large_image">',
    '<meta name="twitter:title" content="' + echapper(nom) + '">',
    '<meta name="twitter:description" content="' + echapper(desc) + '">',
    '<meta name="twitter:image" content="' + echapper(image) + '">',
  ].join("\n");
  return html.replace("<title>Serveur · Cloudex</title>", "<title>" + echapper(nom) + " · Cloudex</title>")
    .replace('<meta name="theme-color" content="#1d1b19">', '<meta name="theme-color" content="' + cle + '">\n' + balises);
}
async function reponsePage(req, env, id, origine, chemin) {
  const s = await vueServeur(env, id);
  const html = await pageDe(id, s, origine, chemin);
  return new Response(req.method === "HEAD" ? null : html, { headers: { ...ENTETES_PAGE, "Cache-Control": "public, max-age=60", "Content-Security-Policy": CSP_SERVEUR, "X-Robots-Tag": "noindex" } });
}

// Image de l'aperçu d'un serveur (/apercu/<id>.png?v=…), gardée une journée dans le cache de
// Cloudflare sous son empreinte : redessinée seulement quand l'hôte ou les joueurs changent.
async function vignette(req, env, id, ctx) {
  const url = new URL(req.url);
  const cache = caches.default, cle = new Request("https://cloudex.exemple.com/apercu/" + id + ".png?v=" + (url.searchParams.get("v") || ""));
  const garde = await cache.match(cle);
  if (garde) return garde;
  if (env.LIMITE_TABLEAU) {
    const { success } = await env.LIMITE_TABLEAU.limit({ key: ipVisiteur(req) });
    if (!success) return new Response(null, { status: 429 });
  }
  const s = await vueServeur(env, id);
  if (!s) return new Response(null, { status: 404 });
  let png;
  try {
    png = await dessinerVignette(etatVignette(s), couleurCle(id));
  } catch (e) {
    return Response.redirect("https://cloudex.exemple.com/apercu.jpg", 302);
  }
  const rep = new Response(png, { headers: { "Content-Type": "image/png", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" } });
  const copie = rep.clone();
  if (ctx) ctx.waitUntil(cache.put(cle, copie)); else await cache.put(cle, copie);
  return rep;
}
const PAGES_RESERVEES = new Set(["telecharger", "api", "apercu", "apercu.jpg", "index.html"]);

// Icône d'inventaire d'un bloc (coffre, terre cuite…), dessiné en 3D par le jeu : le rendu du wiki
// Minecraft (« Invicon_<nom anglais>.png »), relayé ici parce que le wiki refuse d'être affiché sur
// une autre origine. Gardé 30 jours dans le cache de Cloudflare ; seul un défaut de cache compte
// dans la limite d'appels.
const NOM_ICONE = /^[A-Za-z0-9_'().,!-]{1,80}$/;
async function icone(req, env, url) {
  const nom = url.searchParams.get("nom") || "";
  if (!NOM_ICONE.test(nom)) return new Response(null, { status: 400 });
  const cle = new Request("https://cloudex.exemple.com/api/icone?nom=" + encodeURIComponent(nom));
  const cache = caches.default;
  const garde = await cache.match(cle);
  if (garde) return garde;
  if (env.LIMITE_TABLEAU) {
    const { success } = await env.LIMITE_TABLEAU.limit({ key: ipVisiteur(req) });
    if (!success) return new Response(null, { status: 429 });
  }
  let r;
  try {
    r = await fetch("https://minecraft.wiki/images/Invicon_" + encodeURIComponent(nom) + ".png", { headers: { "User-Agent": "cloudex-site (tableau de bord Minecraft)" } });
  } catch (e) {
    return new Response(null, { status: 502 });
  }
  const type = r.headers.get("Content-Type") || "";
  const reponse = r.ok && type.startsWith("image/png")
    ? new Response(r.body, { headers: { "Content-Type": "image/png", "Cache-Control": "public, max-age=2592000", "X-Content-Type-Options": "nosniff" } })
    : new Response(null, { status: 404, headers: { "Cache-Control": "public, max-age=86400" } });
  await cache.put(cle, reponse.clone());
  return reponse;
}

async function api(req, env, url) {
  if (req.method !== "GET") return json({ erreur: "methode" }, 405);
  if (url.pathname === "/api/icone") return icone(req, env, url);
  if (!env.JEU) return json({ erreur: "indisponible" }, 503);
  if (env.LIMITE_TABLEAU) {
    const { success } = await env.LIMITE_TABLEAU.limit({ key: ipVisiteur(req) });
    if (!success) return json({ erreur: "trop" }, 429);
  }
  // Caddy demande s'il peut faire un certificat pour ce nom : oui si c'est l'adresse d'un serveur.
  if (url.pathname === "/api/domaine") {
    try {
      const r = await env.JEU.fetch(new Request("https://survie-gifi/public/domaine?domain=" + encodeURIComponent(url.searchParams.get("domain") || "")));
      return new Response(r.body, { status: r.status, headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" } });
    } catch (e) {
      return json({ erreur: "serveurs" }, 502);
    }
  }
  const route = { "/api/serveur": "/public/serveur", "/api/joueurs": "/public/joueurs", "/api/joueur": "/public/joueur" }[url.pathname];
  const id = url.searchParams.get("id") || "";
  const uuid = (url.searchParams.get("uuid") || "").toLowerCase();
  if (!route) return json({ erreur: "route" }, 404);
  if (!ID.test(id)) return json({ erreur: "absent" }, 404);
  if (route === "/public/joueur" && !/^[0-9a-f-]{36}$/.test(uuid)) return json({ erreur: "uuid" }, 400);
  try {
    const r = await env.JEU.fetch(new Request("https://survie-gifi" + route + "?id=" + id + (route === "/public/joueur" ? "&uuid=" + uuid : "")));
    return new Response(r.body, { status: r.status, headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" } });
  } catch (e) {
    return json({ erreur: "serveurs" }, 502);
  }
}

export default {
  async fetch(req, env, ctx) {
    const url = new URL(req.url);
    if (url.pathname === "/telecharger") return telecharger(req, env);
    if (url.pathname.startsWith("/api/")) return api(req, env, url);
    if (req.method !== "GET" && req.method !== "HEAD") return new Response(null, { status: 405 });
    // À l'adresse d'un serveur (par Caddy, sur le VPS du relais) : sa page à la racine.
    const hote = hoteRelaye(req);
    if (hote && url.pathname === "/") {
      let id = null;
      try {
        const r = await env.JEU.fetch(new Request("https://survie-gifi/public/domaine?domain=" + encodeURIComponent(hote)));
        if (r.ok) id = (await r.json()).id;
      } catch (e) {}
      return id ? reponsePage(req, env, id, "https://" + hote, "/") : Response.redirect("https://cloudex.exemple.com/", 302);
    }
    if (url.pathname === "/") return new Response(req.method === "HEAD" ? null : page, { headers: ENTETES_PAGE });
    if (url.pathname === "/apercu.jpg") {
      return new Response(req.method === "HEAD" ? null : apercu, {
        headers: { "Content-Type": "image/jpeg", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" },
      });
    }
    if (url.pathname === "/index.html") return Response.redirect(url.origin + "/", 301);
    const apercuServeur = /^\/apercu\/([a-z0-9-]{1,40})\.png$/.exec(url.pathname);
    if (apercuServeur) return vignette(req, env, apercuServeur[1], ctx);
    const id = url.pathname.slice(1).replace(/\/$/, "");
    if (ID.test(id) && !PAGES_RESERVEES.has(id)) return reponsePage(req, env, id, url.origin, "/" + id);
    return new Response("Page introuvable.", { status: 404, headers: { "Content-Type": "text/plain; charset=utf-8" } });
  },
};
