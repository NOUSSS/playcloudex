// Worker « cloudex-site » : sert les pages de Cloudex, et donne Cloudex.zip.
//   SEAU            : bucket R2 « cloudex-site », qui ne contient que Cloudex.zip.
//   CODE_INVITATION : secret (site\code-invitation.txt).
//   JEU             : liaison vers le Worker « cloudex-serveurs ». Le site n'y appelle que ses routes publiques (/public/…)
//                     et celles du site (/site/…, avec CLE_SITE : compte, lien avec les PC, adresses, repères).
//   LIMITE, LIMITE_TABLEAU : débit par IP, pour les codes et pour /api/.
//   LIMITE_IMAGES   : à part : une page Palworld demande des centaines d'images d'un coup, qui faisaient refuser les
//                     données.
//   SITE, DOMAINE   : réglages de l'installation, mis dans les pages à la place de {{SITE}} et {{DOMAINE}}.
//   CLOUD           : adresse du Worker des serveurs, donnée par /api/cloud à qui a un bon code.
//                     {{CHEZ}} : « @<installation> » dans les liens qui ouvrent l'appli.
//                     EXEMPLE (facultatif) : le serveur du bouton « Voir une vraie page » de la landing.
// Déploiement : site\deployer.ps1.
import page from "./index.html";
import pageServeur from "./serveur.html";
import pageListe from "./liste.html"; // accueil d'une installation guidée : ses serveurs
// Piloter depuis le site : morceaux de page (style et script) ajoutés aux pages à la place de {{PILOTE}}.
import commun from "./commun.html";              // couleurs, polices et boutons de toutes les pages, à la place de {{COMMUN}}
import morceauPilote from "./pilote.html";     // connexion, lien avec les PC du compte, menu, Héberger, console
import morceauJoueurs from "./joueurs.html";   // expulser, bannir, nommer opérateur
import morceauGestion from "./gestion.html";   // créer et régler un serveur, sauvegardes
import morceauMods from "./mods.html";         // mods et plugins
import { fairePack, deSonProjet, ajouterAuZip } from "./pack.js";         // pack des potes (.mrpack)
import morceauConsoles from "./consoles.html"; // jouer depuis une console
import morceauWrapped from "./wrapped.html"; // le mois raconté
import morceauPoste from "./poste.html";       // ce PC (box, pare-feu), Mon compte
import pageUtilitaire from "./utilitaire.html"; // /utilitaire : enchantements, minerais, potions, Nether (même page pour tous)
import donneesPalworld from "./utilitaire-palworld.json"; // module texte : pals, élevage, recettes (site/outils/releve-paldb.py)
import cartePalworld from "./utilitaire-palworld-carte.json"; // module texte : zones des pals et repères (site/outils/releve-carte-palworld.py)
import donneesMinecraft from "./utilitaire-minecraft.json"; // module texte : objets, recettes, sources (site/outils/releve-minecraft.py)
import apercu from "./apercu.jpg"; // image des liens partagés (og:image), première vue du site en 1200 × 630
import photoPvp from "./creation-pvp.jpg"; // le serveur PvP, dans « Nouveau serveur »
import mondeNormal from "./creation-monde-normal.jpg";
import mondePlat from "./creation-monde-flat.jpg";
import mondeAmplifie from "./creation-monde-amplified.jpg";
import mondeGrandsBiomes from "./creation-monde-large_biomes.jpg";

const CSP = [
  "default-src 'self'",
  "script-src {{SCRIPTS}}",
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
// Elle peut aussi s'afficher dans l'appli Cloudex (vue « Page », iframe de https://appli.survie, l'hôte
// virtuel de WebView2), et nulle part ailleurs.
const CSP_SERVEUR = CSP.replace("img-src 'self' data:", "img-src 'self' data: https://mc-heads.net " + MCASSET + " https://cdn.modrinth.com")
  .replace("connect-src 'self'", "connect-src 'self' " + MCASSET + " https://api.modrinth.com https://fill.papermc.io")
  .replace("frame-ancestors 'none'", "frame-ancestors https://appli.survie");

// Utilitaire : icônes et police du jeu chez mcasset ; s'affiche seule, dans l'appli (bouton livre du rail) ou dans la
// page d'un serveur (menu, pilote.html).
const CSP_UTILITAIRE = CSP.replace("img-src 'self' data:", "img-src 'self' data: " + MCASSET)
  .replace("connect-src 'self'", "connect-src 'self' " + MCASSET)   // police du jeu (font/include/default.json)
  .replace("frame-ancestors 'none'", "frame-ancestors 'self' https://appli.survie");

// Accueil d'une installation guidée : têtes des joueurs, images du jeu, modpacks de Modrinth (création).
const CSP_LISTE = CSP.replace("img-src 'self' data:", "img-src 'self' data: https://mc-heads.net " + MCASSET + " https://cdn.modrinth.com")
  .replace("connect-src 'self'", "connect-src 'self' https://api.modrinth.com https://fill.papermc.io");

// Têtes des joueurs du menu « Mes serveurs » chez mc-heads.net, comme sur la page d'un serveur.
const CSP_PAGE = CSP.replace("img-src 'self' data:", "img-src 'self' data: https://mc-heads.net");

const ENTETES_PAGE = {
  "Content-Type": "text/html; charset=utf-8",
  "Cache-Control": "public, max-age=300",
  "X-Content-Type-Options": "nosniff",
  "Referrer-Policy": "strict-origin-when-cross-origin",
  // Toujours en HTTPS (le code d'invitation et celui d'un serveur se tapent sur ces pages).
  "Strict-Transport-Security": "max-age=31536000",
};

// Les pages que la fenêtre Cloudex ouvre (« leger ») : elle garde leurs gros styles et scripts (/m/<empreinte>.js), et le cookie
// « cloudex-m » dit lesquels elle a. Les autres restent dans la page : les demander à part retarderait le premier affichage. Un
// navigateur ordinaire reçoit toujours la page entière. Arrêt d'urgence : false, et le site d'avant revient.
const ALLEGER = true;
const GROS = 5000;
const morceaux = new Map();   // empreinte -> { texte, js }
// Page allégée : un morceau qui échoue, ou ne répond pas en 10 s (l'appli laisse 20 s au site), la recharge. Rechargée, une page est
// toujours entière (servirPage), et « f » la garde entière un jour. stop() : des demandes sans réponse prennent toutes les connexions.
// Déjà « complete » : la personne a arrêté le chargement.
const SECOURS = `<script>(() => {
  let rate = false;
  const revenir = () => {
    if (rate || document.readyState === "complete") return;
    rate = true;
    document.cookie = "cloudex-m=f; Path=/; Max-Age=86400; Secure; SameSite=Lax";
    window.stop();
    location.reload();
  };
  addEventListener("error", (e) => { if (/\\/m\\/\\w+\\.(js|css)$/.test(e.target.src || e.target.href || "")) revenir(); }, true);
  setTimeout(() => { if (document.readyState === "loading") revenir(); }, 10000);
})();</script>`;
// Page entière affichée dans la fenêtre Cloudex : ce qu'elle contenait est repris un par un, à la plus basse priorité, pour la
// prochaine fois. Sans cookie, rien.
const RETENIR = `<script>window.chrome && window.chrome.webview && addEventListener("load", () => setTimeout(async () => {
  const lire = () => (/(?:^|; )cloudex-m=([0-9a-f.]*)/.exec(document.cookie) || [])[1];
  const poser = (l) => { document.cookie = "cloudex-m=" + [...new Set(l)].slice(0, 24).join(".") + "; Path=/; Max-Age=31536000; Secure; SameSite=Lax"; return lire(); };
  if (lire() === "f" || !poser((lire() || "0").split("."))) return;
  try {
    for (const e of document.querySelectorAll("script[data-m], style[data-m]")) {
      const r = await fetch("/m/" + e.dataset.m + (e.localName === "script" ? ".js" : ".css"), { priority: "low" });
      if (!r.ok) return;
      await r.arrayBuffer();
      poser([e.dataset.m, ...(lire() || "0").split(".")]);
    }
  } catch (e) {}
}, 3000));</script>`;
async function preparer(modele, leger) {
  let p = preparees.get(modele);
  if (p) return p;
  const fins = (t) => t.replace(/\r\n?/g, "\n"), calculs = new Map(), sri = (h) => "sha256-" + btoa(String.fromCharCode(...h));
  const sha = (t) => calculs.get(t) || calculs.set(t, crypto.subtle.digest("SHA-256", new TextEncoder().encode(t)).then((h) => new Uint8Array(h))).get(t);
  const textes = [/<script(?![^>]*application\/json)[^>]*>([\s\S]*?)<\/script>/g, /<link [^>]*\sonload="([^"]*)"/g].flatMap((re) => [...(leger ? modele + SECOURS + RETENIR : modele).matchAll(re)].map((m) => fins(m[1])));
  const permis = (await Promise.all([...new Set(textes)].map(sha))).map((h) => "'" + sri(h) + "'");
  const gros = !leger ? [] : await Promise.all([...modele.matchAll(/<(style|script)>([\s\S]*?)<\/\1>/g)].filter((m) => m[2].length > GROS).map(async (m) => {
    const texte = fins(m[2]), h = await sha(texte), n = Array.from(h.slice(0, 6), (o) => o.toString(16).padStart(2, "0")).join(""), js = m[1] === "script", entier = ' integrity="' + sri(h) + '"';
    morceaux.set(n, { texte, js });
    return { n, bloc: m[0], renvoi: js ? '<script src="/m/' + n + '.js"' + entier + '></script>' : '<link rel="stylesheet" href="/m/' + n + '.css"' + entier + '>' };
  }));
  preparees.set(modele, p = { permis: "'unsafe-hashes' " + permis.join(" "), gros });
  return p;
}

// Seule porte des pages. Le navigateur n'y lance que les scripts écrits ici, reconnus à leur empreinte : du code glissé dans un nom
// ou un message reste du texte. « modele » : la page d'avant tout contenu reçu, jamais celle qu'on envoie.
const preparees = new Map();
async function servirPage(req, modele, csp, { html = modele, leger = false, ...entetes } = {}) {
  const { permis, gros } = await preparer(modele, leger && ALLEGER), rechargee = /max-age=0|no-cache/.test(req.headers.get("Cache-Control") || "");
  const siens = rechargee ? [] : (/(?:^|;\s*)cloudex-m=([0-9a-f.]+)/.exec(req.headers.get("Cookie") || "") || ["", ""])[1].split(".");
  let page = "", lu = 0, allegee = false, manque = false;
  for (const { n, bloc, renvoi } of gros) {
    const i = html.indexOf(bloc, lu), garde = siens.includes(n);
    if (i < 0) continue;
    page += html.slice(lu, i) + (garde ? (allegee ? "" : SECOURS) + renvoi : bloc.replace(">", ' data-m="' + n + '">'));
    lu = i + bloc.length;
    if (garde) allegee = true; else manque = true;
  }
  page += manque ? html.slice(lu).replace(/<\/body>\s*<\/html>\s*$/, (fin) => RETENIR + fin) : html.slice(lu);
  const h = { ...ENTETES_PAGE, ...entetes, "Content-Security-Policy": csp.replace("{{SCRIPTS}}", () => permis) };
  if (allegee) {   // propre à ce navigateur
    h["Cache-Control"] = h["Cache-Control"].replace("public", "private");
    h["Content-Security-Policy"] = h["Content-Security-Policy"].replace("style-src ", "style-src 'self' ");
  }
  return new Response(req.method === "HEAD" ? null : page, { headers: h });
}

// Un morceau. Inconnu, il est d'une autre version : jamais gardé, la page se recharge (SECOURS).
async function morceau(req, env, url) {
  const [, n] = /^\/m\/([0-9a-f]{12})\.(?:js|css)$/.exec(url.pathname) || [];
  for (const [nom, html] of [["serveur", pageServeur], ["liste", pageListe]]) if (ALLEGER && n && !morceaux.has(n)) await preparer(reglee(nom, html, env, url), true);
  const m = morceaux.get(n);
  if (!m) return new Response(null, { status: 404, headers: { "Cache-Control": "no-store" } });
  return new Response(req.method === "HEAD" ? null : m.texte, { headers: { "Content-Type": (m.js ? "text/javascript" : "text/css") + "; charset=utf-8", "Cache-Control": "public, max-age=31536000, immutable", "X-Content-Type-Options": "nosniff" } });
}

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

// Le code d'un serveur, même tapé à l'accueil (sans id).
async function invite(req, env, id, code) {
  if (!env.JEU || !env.CLE_SITE) return false;
  try {
    if (!id) return (await env.JEU.fetch(new Request("https://cloudex-serveurs/serveur", { headers: { "X-Code": String(code).slice(0, 60) } }))).ok;
    return ID.test(id) && !!(await (await versJeu(req, env, "/site/adresses", { method: "POST", body: JSON.stringify({ id, code: String(code) }) })).json()).adresses;
  } catch (e) { return false; }
}

// Corps JSON d'une demande, lu par morceaux ; plus de 64 Ko : null, comme un corps illisible.
async function corpsJson(req) {
  const decodeur = new TextDecoder();
  let texte = "", n = 0;
  try {
    for (const lecteur = req.body.getReader(); ;) {
      const { done, value } = await lecteur.read();
      if (done) return JSON.parse(texte + decodeur.decode());
      n += value.length;
      if (n > 65536) { lecteur.cancel().catch(() => {}); return null; }
      texte += decodeur.decode(value, { stream: true });
    }
  } catch (e) { return null; }
}

// L'appli est publique : sans code (GET, ou POST sans « code »), elle part seule et demande l'invitation au premier lancement. Un
// mauvais code est refusé, pour que la personne le sache avant d'installer.
async function telecharger(req, env, url) {
  if (req.method !== "POST" && req.method !== "GET") return json({ erreur: "methode" }, 405);
  if (!env.SEAU) return json({ erreur: "absent" }, 404);   // installation guidée : Cloudex se prend dans ses versions publiques
  if (req.method === "POST" && !ecritureDeLaPage(req, url)) return json({ erreur: "origine" }, 400);
  if (await depasse(env.LIMITE, connexion(req))) return json({ erreur: "trop" }, 429);
  let code = "", id = "", heberger = false;
  if (req.method === "POST") try { ({ code, id, heberger } = await corpsJson(req)); } catch {}
  const attendu = normaliser(env.CODE_INVITATION);
  const general = !!code && !!attendu && await egal(normaliser(code), attendu);
  if (code && !general && !(await invite(req, env, id, code))) return json({ erreur: "code" }, 403);
  const zip = await env.SEAU.get("Cloudex.zip");
  if (!zip) return json({ erreur: "absent" }, 503);
  // Venu d'une invitation : le code part avec l'appli, qui s'ouvre sur ce serveur et l'héberge si c'était demandé (Cloudex.cs, LireInvitation).
  const octets = !general && code ? ajouterAuZip(new Uint8Array(await new Response(zip.body).arrayBuffer()), "Cloudex/app/invitation.txt", String(code).replace(/@.*/s, "").trim().toUpperCase().replace(/[^0-9A-Z]+/g, "-") + (heberger === true ? "\nheberger" : "")) : null;
  return new Response(octets || zip.body, {
    headers: {
      "Content-Type": "application/zip",
      "Content-Disposition": 'attachment; filename="Cloudex.zip"',
      "Content-Length": String(octets ? octets.length : zip.size),
      "Cache-Control": "no-store",
      "X-Robots-Tag": "noindex",
    },
  });
}

// ------------------------------------------------------------------ page d'un serveur
//
// https://<site>/<id>, sans code. Les /api/ passent tels quels aux routes publiques du Worker des serveurs
// (/public/…). Les adresses <id>.<domaine> ne peuvent pas porter la page : elles visent la box de l'hôte.
const ID = /^[a-z0-9-]{1,40}$/;

// Une demande d'un autre Worker (CF-Worker) : son adresse n'est pas celle d'un visiteur.
const ipVisiteur = (req) => (!req.headers.has("CF-Worker") && req.headers.get("CF-Connecting-IP")) || "inconnue";
// La clé des limites : l'IPv4, ou le /64 en IPv6 (comme prefixeIp, cloudex-serveurs.js).
function connexion(req) {
  const ip = ipVisiteur(req);
  if (!ip.includes(":")) return ip;
  const [debut, fin] = ip.toLowerCase().split("::").map((x) => (x ? x.split(":") : []));
  return [...debut, ...Array(fin ? Math.max(0, 8 - debut.length - fin.length) : 0).fill("0"), ...(fin || [])].slice(0, 4).join(":") + "::/64";
}
const depasse = async (limite, cle) => !!limite && !(await limite.limit({ key: cle })).success;
const trop = (req, env) => depasse(env.LIMITE_TABLEAU, connexion(req));
// Une image relayée de plus pour ce visiteur (seulement quand elle n'est pas en cache).
const tropImages = (req, env) => depasse(env.LIMITE_IMAGES || env.LIMITE_TABLEAU, ipVisiteur(req));
// La page d'un serveur et l'aperçu de son lien (Discord ne lance pas le script de la page). Seulement ce qui
// ne change pas : un aperçu n'est jamais remis à jour, donc ni image, ni couleur, ni qui héberge.
// Toujours noindex.
const echapper = (t) => String(t).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

async function vueServeur(env, id) {
  try {
    const r = await env.JEU.fetch(new Request("https://cloudex-serveurs/public/serveur?id=" + id));
    return r.ok ? await r.json() : null;
  } catch (e) {
    return null;
  }
}
function description(s) {
  return "Serveur Minecraft sur Cloudex : joueurs, classements et stuff.";   // jamais l'adresse : elle demande le code
}
function pageDe(modele, id, s, url, adresse) {
  const origine = url.origin;
  // Sans theme-color : Discord en ferait la couleur du liseré de l'aperçu.
  let html = modele.replace('<meta name="cloudex-serveur" content="">', '<meta name="cloudex-serveur" content="' + id + '"' + (adresse ? ' data-adresse="' + adresse + '"' : "") + ">")
    .replace(/<meta name="theme-color"[^>]*>\n?/, "");
  if (!s) return html;
  const nom = s.nom || id, desc = description(s);
  const balises = [
    '<meta name="description" content="' + echapper(desc) + '">',
    '<meta property="og:type" content="website">',
    '<meta property="og:site_name" content="Cloudex">',
    '<meta property="og:locale" content="fr_FR">',
    '<meta property="og:title" content="' + echapper(nom) + '">',
    '<meta property="og:description" content="' + echapper(desc) + '">',
    '<meta property="og:url" content="' + echapper(origine + "/" + (adresse || id)) + '">',
    '<meta name="twitter:card" content="summary">',
    '<meta name="twitter:title" content="' + echapper(nom) + '">',
    '<meta name="twitter:description" content="' + echapper(desc) + '">',
  ].join("\n");
  // L'état du serveur dans la page : le premier affichage n'attend pas /api/serveur.
  const etat = '<script type="application/json" id="etatServeur">' + JSON.stringify(s).replace(/</g, "\\u003c") + "</script>";
  return html.replace("<title>Serveur · Cloudex</title>", () => "<title>" + echapper(nom) + " · Cloudex</title>\n" + balises + "\n" + etat);
}
// L'adresse d'une page est l'identifiant du serveur ou son nom (serveurDeLaPage, cloudex-serveurs.js) ; la page, elle, ne se sert que de l'identifiant.
const pagesConnues = new Map();   // adresse demandée -> { id, adresse }
async function reponsePage(req, env, demandee, url) {
  // Trop de demandes : la page sans son état, qu'elle ira lire elle-même. Une adresse jamais vue se demande quand même, pour savoir de quel serveur il s'agit.
  const modele = reglee("serveur", pageServeur, env, url), s = req.method === "HEAD" || (await trop(req, env) && pagesConnues.has(demandee)) ? null : await vueServeur(env, demandee);
  if (s) pagesConnues.set(demandee, { id: s.id, adresse: s.adresse && !PAGES_RESERVEES.has(s.adresse) ? s.adresse : s.id });
  const { id, adresse } = pagesConnues.get(demandee) || { id: demandee };   // sans adresse : la page demandera elle-même qui c'est
  return servirPage(req, modele, CSP_SERVEUR, { leger: true, html: pageDe(modele, id, s, url, adresse), "X-Robots-Tag": "noindex" });
}
const PAGES_RESERVEES = new Set(["presentation", "telecharger", "api", "apercu.jpg", "creation-pvp.jpg", "index.html", "utilitaire", "entrer"]);

// Absente à la source (404, 410) : c'est une réponse, gardée 24 h. Le reste peut être passager : 502 sans
// rien garder, pour que la prochaine demande réessaie.
function sansImage(statut) {
  return statut === 404 || statut === 410
    ? new Response(null, { status: 404, headers: { "Cache-Control": "public, max-age=86400" } })
    : new Response(null, { status: 502, headers: { "Cache-Control": "no-store" } });
}

async function imageRelayee(req, env, cle, source, sorte, pour) {
  const cache = caches.default;
  const garde = await cache.match(cle);
  if (garde) return garde;
  if (await tropImages(req, env)) return new Response(null, { status: 429, headers: { "Retry-After": "5" } });
  let r;
  try {
    r = await fetch(source, { headers: { "User-Agent": "cloudex-site (" + pour + ")" } });
  } catch (e) {
    return new Response(null, { status: 502 });
  }
  const type = r.headers.get("Content-Type") || "";
  const reponse = r.ok && type.startsWith(sorte)
    ? new Response(r.body, { headers: { "Content-Type": sorte, "Cache-Control": "public, max-age=2592000", "X-Content-Type-Options": "nosniff" } })
    : sansImage(r.status);
  if (reponse.status !== 502) await cache.put(cle, reponse.clone());
  return reponse;
}

// Icône d'un bloc dessiné en 3D : le rendu du wiki Minecraft (« Invicon_<nom anglais>.png »), relayé parce
// que le wiki refuse d'être affiché ailleurs. Gardé 30 jours ; seul un défaut de cache compte dans la limite
// des images.
const NOM_ICONE = /^[A-Za-z0-9_'().,!-]{1,80}$/;
function icone(req, env, url) {
  const nom = url.searchParams.get("nom") || "";
  if (!NOM_ICONE.test(nom)) return new Response(null, { status: 400 });
  const cle = new Request(url.origin + "/api/icone?nom=" + encodeURIComponent(nom));
  return imageRelayee(req, env, cle, "https://minecraft.wiki/images/Invicon_" + encodeURIComponent(nom) + ".png", "image/png", "tableau de bord Minecraft");
}

// Icône d'un pal et tuiles de la carte de Palpagos (8192 px, 512 px par tuile, z 0 à 4), chez paldb.cc,
// gardées 30 jours. Seul un défaut de cache compte dans la limite des images.
const PALDB = "https://cdn.paldb.cc/image/";
const ID_PAL = /^[A-Za-z][A-Za-z0-9_]{0,60}$/;
const imagePaldb = (req, env, cle, chemin) => imageRelayee(req, env, cle, PALDB + chemin, "image/webp", "page d'un serveur Palworld");
function iconePal(req, env, url) {
  const id = url.searchParams.get("id") || "";
  if (!ID_PAL.test(id)) return new Response(null, { status: 400 });
  // Les pals de l'île de Yakushima ont leurs icônes dans un sous-dossier.
  const dossier = /^Yakushima/.test(id) ? "Yakushima/" : "";
  return imagePaldb(req, env, new Request(url.origin + "/api/pal?id=" + id), "Pal/Texture/PalIcon/Normal/" + dossier + "T_" + id + "_icon_normal.webp");
}
// Icônes des objets et quelques images de l'interface du jeu. p=2 : icônes nommées T_icon_item_… chez paldb.
function objetPalworld(req, env, url) {
  const id = url.searchParams.get("id") || "", p2 = url.searchParams.get("p") === "2";
  if (!ID_PAL.test(id)) return new Response(null, { status: 400 });
  return imagePaldb(req, env, new Request(url.origin + "/api/objet-palworld?id=" + id + (p2 ? "&p=2" : "")),
    "Others/InventoryItemIcon/Texture/" + (p2 ? "T_icon_item_" : "T_itemicon_") + id + ".webp");
}
const UI_PALWORLD = { element: [/^0[0-8]$/, "Pal/Texture/UI/InGame/T_Icon_element_s_"], travail: [/^(0\d|1[0-2])$/, "Pal/Texture/UI/InGame/T_icon_palwork_"],
  rang: [/^0[1-5]$/, "Pal/Texture/UI/Main_Menu/T_icon_skillstatus_rank_arrow_"], symbole: [/^0[0-8]$/, "Pal/Texture/UI/Main_Menu/T_Icon_element_"],
  motif: [/^02$/, "Pal/Texture/UI/Main_Menu/T_prt_pal_skill_base_"],
  // Repères de la carte de l'Utilitaire (boussole du jeu) et pal Alpha.
  boussole: [/^(dungeon|FTtower|EnemyCamp|tower|TreasureMap_01|Bounty)$/, "Pal/Texture/UI/InGame/T_icon_compass_"], ennemi: [/^strong$/, "Pal/Texture/UI/InGame/T_icon_enemy_"],
  // Ateliers des recettes (T_icon_buildObject_…, « BlastFurnace_2 »).
  atelier: [/^[A-Za-z][A-Za-z0-9_]{0,40}$/, "Pal/Texture/BuildObject/PNG/T_icon_buildObject_"] };
function uiPalworld(req, env, url) {
  const sorte = url.searchParams.get("sorte") || "", n = url.searchParams.get("n") || "";
  const u = Object.prototype.hasOwnProperty.call(UI_PALWORLD, sorte) ? UI_PALWORLD[sorte] : null;
  if (!u || !u[0].test(n)) return new Response(null, { status: 400 });
  return imagePaldb(req, env, new Request(url.origin + "/api/ui-palworld?sorte=" + sorte + "&n=" + n), u[1] + n + ".webp");
}
function tuilePalworld(req, env, url) {
  const [z, x, y] = ["z", "x", "y"].map((k) => Number(url.searchParams.get(k)));
  if (![z, x, y].every(Number.isInteger) || z < 0 || z > 4 || x < 0 || y < 0 || x >= 2 ** z || y >= 2 ** z) return new Response(null, { status: 400 });
  // carte=arbre : la carte de l'Arbre-Monde (treemap8 chez paldb, mêmes niveaux et tuiles).
  const arbre = url.searchParams.get("carte") === "arbre";
  return imagePaldb(req, env, new Request(url.origin + "/api/carte-palworld?z=" + z + "&x=" + x + "&y=" + y + (arbre ? "&carte=arbre" : "")),
    (arbre ? "treemap8" : "map8") + "/z" + z + "x" + x + "y" + y + ".webp");
}

// Une écriture ne vient que de la page elle-même (corps en JSON, même origine) : une page piégée ouverte par
// un joueur connecté changerait sinon les repères à sa place.
function ecritureDeLaPage(req, url) {
  const type = (req.headers.get("Content-Type") || "").split(";")[0].trim().toLowerCase();
  return type === "application/json" && req.headers.get("Origin") === "https://" + url.host;
}

// Repères de la carte : changés depuis la page avec le code du serveur, passé au Worker des serveurs
// (route /reperes, en-tête X-Code). 10 essais par minute et par IP, comme le code d'invitation.
async function reperes(req, env, url) {
  if (!ecritureDeLaPage(req, url)) return json({ ok: false, erreur: "origine" }, 400);
  if (!env.JEU) return json({ erreur: "indisponible" }, 503);
  if (await depasse(env.LIMITE, "reperes:" + connexion(req))) return json({ ok: false, erreur: "trop" }, 429);
  const corps = await corpsJson(req);
  if (!corps || !ID.test(corps.id || "")) return json({ ok: false, erreur: "code" }, 400);
  const { code, ...reste } = corps;
  // Sans code : le Worker des serveurs regarde si ce serveur est dans le compte connecté.
  const sansCode = !code;
  if (sansCode && !env.CLE_SITE) return json({ ok: false, erreur: "code" }, 403);
  if (!sansCode && (typeof code !== "string" || code.length > 80)) return json({ ok: false, erreur: "code" }, 400);
  try {
    const r = await env.JEU.fetch(sansCode
      ? new Request("https://cloudex-serveurs/site/reperes", { method: "POST", headers: { "x-site-cle": env.CLE_SITE, "x-ip-visiteur": ipVisiteur(req), "x-session": temoin(req), "content-type": "application/json" }, body: JSON.stringify(reste) })
      : new Request("https://cloudex-serveurs/reperes", { method: "POST", headers: { "x-code": code, "content-type": "application/json" }, body: JSON.stringify(reste) }));
    return new Response(r.body, { status: r.status === 401 ? 403 : r.status, headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" } });
  } catch (e) {
    return json({ ok: false, erreur: "serveurs" }, 502);
  }
}

// Image de la carte (rendue par cloudex-serveurs). L'empreinte (h) est dans l'adresse : gardée une
// semaine, et seul un défaut de cache compte dans la limite des images. Une empreinte périmée ou inventée
// reçoit l'image du moment, sans qu'elle soit gardée.
async function tuile(req, env, url) {
  const id = url.searchParams.get("id") || "", dim = url.searchParams.get("dim") || "";
  const rx = url.searchParams.get("rx") || "", rz = url.searchParams.get("rz") || "", h = url.searchParams.get("h") || "";
  const n = url.searchParams.get("n") || "";   // 1 ou 2 : une vue de loin, plusieurs régions sur une image
  if (!ID.test(id) || !/^(overworld|the_nether|the_end)$/.test(dim) || !/^-?\d{1,6}$/.test(rx) || !/^-?\d{1,6}$/.test(rz) || !/^[0-9a-f]{16}$/.test(h) || !/^[12]?$/.test(n)) return json({ erreur: "tuile" }, 400);
  const cache = caches.default, cle = new Request("https://cloudex-tuiles/" + id + "/" + dim + "/" + (n && "n" + n + "/") + rx + "/" + rz + "/" + h);
  const deja = await cache.match(cle);
  if (deja) return deja;
  if (await tropImages(req, env)) return new Response(null, { status: 429, headers: { "Retry-After": "5" } });
  try {
    const r = await env.JEU.fetch(new Request("https://cloudex-serveurs/public/tuile?id=" + id + "&dim=" + dim + "&rx=" + rx + "&rz=" + rz + "&h=" + h + (n && "&n=" + n)));
    if (r.status !== 200 || r.headers.get("Content-Type") !== "image/png") return json({ erreur: "absent" }, r.status === 200 ? 502 : r.status);
    const exacte = /immutable/.test(r.headers.get("Cache-Control") || "");
    const rep = new Response(r.body, { headers: { "Content-Type": "image/png", "Cache-Control": exacte ? "public, max-age=604800, immutable" : "no-store", "X-Content-Type-Options": "nosniff" } });
    if (exacte) await cache.put(cle, rep.clone());
    return rep;
  } catch (e) {
    return json({ erreur: "serveurs" }, 502);
  }
}

// La page demande si ce visiteur peut changer les repères sans code (serveur de son compte).
async function droitReperes(req, env, url) {
  const id = url.searchParams.get("id") || "";
  if (!env.JEU || !env.CLE_SITE || !ID.test(id)) return json({ reconnu: false });
  try {
    const r = await env.JEU.fetch(new Request("https://cloudex-serveurs/site/reconnu?id=" + id, { headers: { "x-site-cle": env.CLE_SITE, "x-ip-visiteur": ipVisiteur(req), "x-session": temoin(req) } }));
    const j = await r.json().catch(() => ({}));
    return new Response(JSON.stringify({ reconnu: !!j.reconnu }), { headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" } });
  } catch (e) {
    return json({ reconnu: false });
  }
}

// « Mes serveurs » : ceux où la connexion du visiteur est reconnue. Sans le secret CLE_SITE : liste vide, et
// le menu ne s'affiche pas.
const mesServeurs = async (req, env) => { const l = await siensDe(req, env); return l ? json(l) : json({ erreur: "serveurs" }, 502); };
async function siensDe(req, env) {
  if (!env.CLE_SITE || !env.JEU) return { serveurs: [] };
  try {
    const r = await env.JEU.fetch(new Request("https://cloudex-serveurs/site/mes-serveurs", { headers: { "x-site-cle": env.CLE_SITE, "x-ip-visiteur": ipVisiteur(req), "x-session": temoin(req) } }));
    const j = await r.json().catch(() => ({}));
    return r.ok && Array.isArray(j.serveurs) ? { maintenant: j.maintenant || Date.now(), serveurs: j.serveurs } : null;
  } catch (e) {
    return null;   // panne : la page garde ce qu'elle montre, un membre ne passe pas pour un inconnu
  }
}

// ------------------------------------------------------------------ le compte et le lien avec ses PC
//
// Tout se passe dans cloudex-serveurs (canal.js) ; ici, seulement le témoin de connexion, dans un cookie que le
// script de la page ne peut pas lire. « __Host- » : jamais posé par un autre sous-domaine.
const COOKIE = "__Host-cloudex";
const temoin = (req) => (new RegExp("(?:^|;\\s*)" + COOKIE + "=([0-9a-f.]{129})(?:;|$)").exec(req.headers.get("Cookie") || "") || [])[1] || "";
const poserCookie = (v, duree) => COOKIE + "=" + v + "; Path=/; Max-Age=" + duree + "; Secure; HttpOnly; SameSite=Lax";
const versJeu = (req, env, chemin, init = {}) => env.JEU.fetch(new Request("https://cloudex-serveurs" + chemin, { ...init,
  headers: { "x-site-cle": env.CLE_SITE, "x-ip-visiteur": ipVisiteur(req), "x-session": temoin(req), "x-appareil": (req.headers.get("User-Agent") || "").slice(0, 400), "content-type": "application/json",
    ...(env.CLE_SITE_AVANT ? { "x-cle-avant": env.CLE_SITE_AVANT } : {}), ...init.headers } }));   // CLE_SITE renouvelée : canal.js, retrouverCompte

// Le pack des potes d'un serveur moddé, au nom du serveur : /api/pack/<id>.mrpack. Sans extension : ce que la page en montre.
async function pack(req, env, url) {
  const id = (/^\/api\/pack\/([^/.]+)(?:\.mrpack)?$/.exec(url.pathname) || [])[1] || "";
  if (!ID.test(id) || !env.JEU) return json({ erreur: "absent" }, 404);
  if (await trop(req, env)) return json({ erreur: "trop" }, 429);
  const r = await versJeu(req, env, "/public/pack?id=" + id);
  if (!r.ok) return json({ erreur: "absent" }, 404);
  const p = await r.json();
  if (p.modpack && !deSonProjet(p.modpack)) return json({ erreur: "absent" }, 404);
  p.pack = p.pack.filter(deSonProjet);
  if (!url.pathname.endsWith(".mrpack")) return json({ mods: p.pack.map(({ projet, titre, joueurs }) => ({ projet, titre, joueurs })), modpack: p.modpack });
  // Un modpack a déjà son fichier chez Modrinth. Les mods en plus n'y sont pas : la page les donne à ajouter.
  if (p.modpack) return Response.redirect(p.modpack.url, 302);
  return new Response(fairePack(p), { headers: { "Content-Type": "application/x-modrinth-modpack+zip", "Content-Disposition": 'attachment; filename="' + id + '.mrpack"', "Cache-Control": "no-cache", "X-Content-Type-Options": "nosniff", "X-Robots-Tag": "noindex" } });
}

// false : la fenêtre Cloudex garde son interface d'avant (retour en arrière immédiat, sans republier
// l'appli). « admin » : le site seulement chez l'admin ; une installation guidée le montre à tous quand même.
const FENETRE = true;

async function compte(req, env, url) {
  if (!env.JEU || !env.CLE_SITE) return json({ relie: false, erreur: "indisponible" }, req.method === "GET" ? 200 : 503);
  if (url.pathname === "/api/canal") {
    // Un autre site ne peut pas ouvrir ce lien avec le cookie du visiteur.
    if ((req.headers.get("Upgrade") || "").toLowerCase() !== "websocket") return json({ erreur: "websocket" }, 426);
    if (req.headers.get("Origin") !== "https://" + url.host) return json({ erreur: "origine" }, 403);
    return versJeu(req, env, "/site/canal", { headers: { Upgrade: "websocket" } });
  }
  if (url.pathname === "/api/compte" && req.method === "GET") {
    if (!temoin(req)) return json({ relie: false }, 200);
    try { return json(await (await versJeu(req, env, "/site/compte")).json(), 200); }
    catch (e) { return json({ erreur: "serveurs" }, 502); }
  }
  // Les connexions au site de ce compte (écran Sécurité, poste.html).
  if (url.pathname === "/api/compte/securite" && req.method === "GET") {
    try { const r = await versJeu(req, env, "/site/compte/securite"); return json(await r.json(), r.status); }
    catch (e) { return json({ erreur: "serveurs" }, 502); }
  }
  if (req.method !== "POST" || !ecritureDeLaPage(req, url)) return json({ ok: false, erreur: "origine" }, 400);
  if (url.pathname === "/api/compte/sortir") {
    await versJeu(req, env, "/site/compte/sortir", { method: "POST", body: "{}" }).catch(() => {});
    const r = json({ ok: true }, 200);
    r.headers.append("Set-Cookie", poserCookie("", 0));
    return r;
  }
  const corps = await corpsJson(req);
  if (!corps || typeof corps !== "object") return json({ ok: false, erreur: "corps" }, 400);
  // Une phrase ou un code tapés : 10 essais par minute et par IP, comme le code d'invitation.
  if ((url.pathname === "/api/compte/entrer" || corps.code !== undefined) && await depasse(env.LIMITE, "compte:" + connexion(req))) return json({ ok: false, erreur: "trop" }, 429);
  try {
    if (url.pathname === "/api/adresses") {
      if (!ID.test(corps.id || "")) return json({ erreur: "absent" }, 404);
      const r = await versJeu(req, env, "/site/adresses", { method: "POST", body: JSON.stringify({ id: corps.id, code: corps.code }) });
      return json(await r.json(), r.status);
    }
    if (url.pathname === "/api/cestmoi") {
      if (!ID.test(corps.id || "")) return json({ erreur: "absent" }, 404);
      const r = await versJeu(req, env, "/site/cestmoi", { method: "POST", body: JSON.stringify({ id: corps.id, code: corps.code, pseudo: corps.pseudo, quand: corps.quand }) });
      return json(await r.json(), r.status);
    }
    if (url.pathname === "/api/compte/couper") {
      const r = await versJeu(req, env, "/site/compte/couper", { method: "POST", body: JSON.stringify({ id: corps.id }) });
      return json(await r.json(), r.status);
    }
    if (url.pathname === "/api/compte/invitation") {
      const r = await versJeu(req, env, "/site/compte/invitation", { method: "POST", body: JSON.stringify({ id: corps.id }) });
      return json(await r.json(), r.status);
    }
    if (url.pathname !== "/api/compte/entrer") return json({ erreur: "route" }, 404);
    // Un ticket ne remplace la connexion à un autre compte qu'après un oui sur la page (pilote.html, partirDici).
    const actuel = temoin(req), deCompte = (t) => String(t).split(".")[0];
    if (corps.ticket !== undefined && corps.remplacer !== true && actuel && deCompte(actuel) !== deCompte(corps.ticket)) {
      const c = await (await versJeu(req, env, "/site/compte", { headers: { "x-ticket": deCompte(corps.ticket) } })).json();
      if (c.relie && !c.meme) return json({ ok: false, erreur: "autre", pseudo: c.pseudo || null }, 409);
    }
    const r = await versJeu(req, env, "/site/compte/entrer", { method: "POST", body: JSON.stringify({ phrase: corps.phrase, ticket: corps.ticket, appli: corps.appli === true }) });
    const j = await r.json();
    if (!j.ok) return json({ ok: false, erreur: j.erreur }, r.status);
    const rep = json({ ok: true }, 200);
    rep.headers.append("Set-Cookie", poserCookie(j.session, j.duree));
    return rep;
  } catch (e) {
    return json({ ok: false, erreur: "serveurs" }, 502);
  }
}

// /entrer : se connecter. La fenêtre Cloudex l'ouvre avec un ticket à usage unique (/entrer#<ticket>/<id>).
const PAGE_ENTRER = `<!doctype html>
<html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><meta name="robots" content="noindex"><title>Cloudex</title>
<!-- {{COMMUN}} -->
<style>*{box-sizing:border-box}body{margin:0;background:var(--puits);color:var(--texte);font:14px/20px var(--police)}</style>
</head><body data-entrer><svg width="0" height="0" style="position:absolute" aria-hidden="true">${/<symbol id="logo"[^]*?<\/symbol>/.exec(pageServeur)?.[0] || ""}</svg><!-- {{PILOTE}} --></body></html>`;

// Installation guidée (Installation.cs) : le site s'appelle cloudex-web.<installation>.workers.dev. Son
// accueil est la liste de ses serveurs, pas la landing. null : installation faite avec les scripts.
function installation(env) {
  const m = /^cloudex-web\.([a-z0-9-]{1,63})\.workers\.dev$/.exec(env.SITE || "");
  return m ? m[1] : null;
}

// Tous les serveurs de l'installation guidée, null si le Worker des serveurs ne répond pas.
async function tousLesServeurs(env) {
  try {
    const r = await env.JEU.fetch(new Request("https://cloudex-serveurs/site/serveurs", { headers: { "x-site-cle": env.CLE_SITE } }));
    const j = await r.json();
    return r.ok && Array.isArray(j.serveurs) ? j : null;
  } catch (e) {
    return null;
  }
}
// La liste est dans la page : le premier affichage n'attend pas /api/serveurs.
async function accueilListe(req, env, url) {
  // Installation guidée : tous ses serveurs. Sinon, seulement ceux de ce visiteur.
  const chez = installation(env);
  const liste = req.method === "HEAD" || await trop(req, env) ? null : await (chez ? tousLesServeurs(env) : siensDe(req, env));
  const modele = reglee("liste", pageListe, env, url);
  let html = modele;
  if (!chez) html = html.replace("<body>", "<body data-prive>").replace(/href="[^"]*Cloudex\.zip"/, 'href="/telecharger"');
  if (liste) html = html.replace('<script type="application/json" id="etatServeurs"></script>', () => '<script type="application/json" id="etatServeurs">' + JSON.stringify(liste).replace(/</g, "\\u003c") + "</script>");
  return servirPage(req, modele, CSP_LISTE, { leger: true, html, "Cache-Control": chez ? "no-cache" : "private, no-store", "X-Robots-Tag": "noindex" });
}

// Où est le cloud de ces serveurs : un Cloudex qui en suit un autre l'apprend du site, avec le code d'un serveur
// d'ici (Connexion.DemanderAdresse).
async function cloud(req, env) {
  const chez = installation(env), adresse = env.CLOUD || (chez && "https://cloudex." + chez + ".workers.dev"), code = req.headers.get("X-Code") || "";
  if (!adresse || !env.JEU) return json({ erreur: "absent" }, 404);
  if (await depasse(env.LIMITE, "cloud " + connexion(req))) return json({ erreur: "trop" }, 429);
  const r = code && code.length <= 60 ? await env.JEU.fetch(new Request("https://cloudex-serveurs/serveur", { headers: { "X-Code": code } })).catch(() => null) : { status: 401 };
  if (!r) return json({ erreur: "serveurs" }, 502);
  return r.ok ? json({ url: adresse }, 200) : r.status === 401 ? json({ erreur: "code" }, 403) : json({ erreur: "serveurs" }, 502);
}

async function api(req, env, url) {
  if (url.pathname === "/api/fenetre") return json({ fenetre: FENETRE === true || (FENETRE === "admin" && !!installation(env)), admin: FENETRE === "admin" }, 200);
  if (/^\/api\/(compte(\/[a-z]+)?|canal|adresses|cestmoi)$/.test(url.pathname)) {
    if (await trop(req, env)) return json({ erreur: "trop" }, 429);
    return compte(req, env, url);
  }
  if (url.pathname === "/api/reperes" && req.method === "POST") return reperes(req, env, url);
  if (req.method !== "GET") return json({ erreur: "methode" }, 405);
  if (url.pathname === "/api/cloud") return cloud(req, env);
  if (url.pathname.startsWith("/api/pack/")) return pack(req, env, url);
  if (url.pathname === "/api/icone") return icone(req, env, url);
  if (url.pathname === "/api/pal") return iconePal(req, env, url);
  if (url.pathname === "/api/carte-palworld") return tuilePalworld(req, env, url);
  if (url.pathname === "/api/objet-palworld") return objetPalworld(req, env, url);
  if (url.pathname === "/api/ui-palworld") return uiPalworld(req, env, url);
  if (!env.JEU) return json({ erreur: "indisponible" }, 503);
  if (url.pathname === "/api/tuile") return tuile(req, env, url);
  if (await trop(req, env)) return json({ erreur: "trop" }, 429);
  if (url.pathname === "/api/reperes/droit") return droitReperes(req, env, url);
  if (url.pathname === "/api/mes-serveurs") return mesServeurs(req, env);
  if (url.pathname === "/api/serveurs" && installation(env)) {
    const liste = await tousLesServeurs(env);
    return liste ? json(liste) : json({ erreur: "serveurs" }, 502);
  }
  const route = { "/api/serveur": "/public/serveur", "/api/joueurs": "/public/joueurs", "/api/joueur": "/public/joueur", "/api/icone-serveur": "/public/icone",
    "/api/progres": "/public/progres", "/api/carte": "/public/carte", "/api/pals": "/public/pals", "/api/morts": "/public/morts", "/api/semaine": "/public/semaine", "/api/recap": "/public/recap" }[url.pathname];
  const id = url.searchParams.get("id") || "";
  const uuid = (url.searchParams.get("uuid") || "").toLowerCase();
  if (!route) return json({ erreur: "route" }, 404);
  if (!ID.test(id)) return json({ erreur: "absent" }, 404);
  // UUID de Minecraft, ou UID d'un joueur de Palworld (32 chiffres hexadécimaux).
  if (route === "/public/joueur" && !/^([0-9a-f-]{36}|[0-9a-f]{32})$/.test(uuid)) return json({ erreur: "uuid" }, 400);
  // Les pals d'un joueur de Palworld d'une espèce (fenêtre d'un pal du Paldex de sa fiche).
  const espece = url.searchParams.get("espece") || "";
  if (route === "/public/pals" && (!/^[0-9a-f]{32}$/.test(uuid) || !/^[A-Za-z][A-Za-z0-9_]{0,60}$/.test(espece))) return json({ erreur: "parametres" }, 400);
  let suite = "";
  if (route === "/public/joueur") suite = "&uuid=" + uuid;
  if (route === "/public/pals") suite = "&uuid=" + uuid + "&espece=" + espece;
  if (route === "/public/recap") { const mois = url.searchParams.get("mois") || ""; if (!/^\d{4}-\d\d$/.test(mois)) return json({ erreur: "parametres" }, 400); suite = "&mois=" + mois; }
  try {
    const r = await env.JEU.fetch(new Request("https://cloudex-serveurs" + route + "?id=" + id + suite));
    // L'icône du serveur : une image, gardée 5 minutes par le navigateur.
    if (route === "/public/icone") {
      const type = r.headers.get("Content-Type") === "image/png" ? "image/png" : "text/plain; charset=utf-8";
      return new Response(r.body, { status: r.status, headers: { "Content-Type": type, "Cache-Control": "public, max-age=300", "X-Content-Type-Options": "nosniff" } });
    }
    return new Response(r.body, { status: r.status, headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" } });
  } catch (e) {
    return json({ erreur: "serveurs" }, 502);
  }
}

// Les pages avec leurs réglages, une fois par isolat. Une installation guidée répond à workers.dev et, si la
// personne l'a voulu, sur son domaine : chaque page garde le nom demandé.
const pagesReglees = new Map();
function reglee(nom, html, env, url) {
  const hote = installation(env) ? url.host : env.SITE || url.host, cle = nom + " " + hote;
  let r = pagesReglees.get(cle);
  if (r === undefined) {
    const site = String(hote).replace(/^https?:\/\//, "").replace(/\/+$/, "");
    const domaine = String(env.DOMAINE || site.split(".").slice(-2).join("."));
    // EXEMPLE : un serveur montré en exemple sur la landing (« Voir une vraie page ») ; sans lui, pas de bouton.
    const exemple = /^[a-z0-9-]{1,40}$/.test(env.EXEMPLE || "") ? env.EXEMPLE : "";
    const chez = installation(env);
    r = html.replace("<!-- {{COMMUN}} -->", () => commun).replace("<!-- {{PILOTE}} -->", () => [morceauPilote, morceauJoueurs, morceauGestion, morceauMods, morceauPoste, morceauConsoles, morceauWrapped].join("\n")).replaceAll("{{SITE}}", site).replaceAll("{{DOMAINE}}", domaine).replaceAll("{{CHEZ}}", chez ? "@" + chez : "");
    r = exemple ? r.replaceAll("{{EXEMPLE}}", exemple) : r.replace(/<div class="exemple">[^\n]*\{\{EXEMPLE\}\}[^\n]*<\/div>\n?/, "");
    pagesReglees.set(cle, r);
  }
  return r;
}

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    // http:// : la même adresse en https (la zone ne force pas HTTPS pour ses autres noms).
    if (url.protocol === "http:") {
      url.protocol = "https:";
      return Response.redirect(url.toString(), 301);
    }
    if (url.pathname === "/telecharger") return telecharger(req, env, url);
    if (url.pathname.startsWith("/api/")) return api(req, env, url);
    if (req.method !== "GET" && req.method !== "HEAD") return new Response(null, { status: 405 });
    if (url.pathname === "/entrer") return servirPage(req, reglee("entrer", PAGE_ENTRER, env, url), CSP_PAGE, { leger: true, "Cache-Control": "no-cache", "X-Robots-Tag": "noindex" });
    if (url.pathname === "/") return accueilListe(req, env, url);
    if (url.pathname.startsWith("/m/")) return morceau(req, env, url);
    // La landing demande le code d'invitation de l'installation faite avec les scripts.
    if (url.pathname === "/presentation" && installation(env)) return Response.redirect(url.origin + "/", 302);
    if (url.pathname === "/presentation") return servirPage(req, reglee("page", page, env, url), CSP_PAGE);
    const photo = { "/apercu.jpg": apercu, "/creation-pvp.jpg": photoPvp,
      "/creation-monde-normal.jpg": mondeNormal, "/creation-monde-flat.jpg": mondePlat, "/creation-monde-amplified.jpg": mondeAmplifie, "/creation-monde-large_biomes.jpg": mondeGrandsBiomes }[url.pathname];
    if (photo) {
      return new Response(req.method === "HEAD" ? null : photo, {
        headers: { "Content-Type": "image/jpeg", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" },
      });
    }
    if (url.pathname === "/index.html") return Response.redirect(url.origin + "/", 301);
    // Données de l'Utilitaire : ne changent qu'avec un nouveau relevé (redéploiement), gardées 1 jour.
    const donneesUtilitaire = { "/utilitaire/palworld.json": donneesPalworld, "/utilitaire/palworld-carte.json": cartePalworld, "/utilitaire/minecraft.json": donneesMinecraft };
    if (Object.hasOwn(donneesUtilitaire, url.pathname)) {
      const d = donneesUtilitaire[url.pathname];
      const texte = typeof d === "string" ? d : JSON.stringify(d);
      return new Response(req.method === "HEAD" ? null : texte, { headers: { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" } });
    }
    if (url.pathname === "/utilitaire" || url.pathname === "/utilitaire/") {
      return servirPage(req, reglee("utilitaire", pageUtilitaire, env, url), CSP_UTILITAIRE);
    }
    const id = url.pathname.slice(1).replace(/\/$/, "");
    if (ID.test(id) && !PAGES_RESERVEES.has(id)) return reponsePage(req, env, id, url);
    return new Response("Page introuvable.", { status: 404, headers: { "Content-Type": "text/plain; charset=utf-8" } });
  },
};
