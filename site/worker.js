// Worker « cloudex-site » : sert la landing page de Cloudex (https://cloudex.exemple.com),
// donne Cloudex.zip à qui entre le code d'invitation, et montre ses serveurs à qui a leur code
// d'accès (page /serveurs, routes /api/…).
//   SEAU            : bucket R2 « cloudex-site », qui ne contient que Cloudex.zip.
//   CODE_INVITATION : secret, le code que l'admin donne à ses amis (site\code-invitation.txt).
//   LIMITE          : limite d'essais par adresse IP (10 par minute).
//   JEU             : liaison de service vers le Worker « survie-gifi » (les serveurs). Le site n'y
//                     fait que des lectures (GET), avec le code d'accès que la page lui donne : il
//                     ne peut rien de plus que l'appli de celui qui a ce code, et bien moins.
//   LIMITE_TABLEAU  : limite d'appels à /api/ par adresse IP (120 par minute).
// Déploiement : site\deployer.ps1.
import page from "./index.html";
import pageServeurs from "./serveurs.html";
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

// ------------------------------------------------------------------ page « Vos serveurs »
//
// La page garde les codes d'accès dans le navigateur et les envoie un par un (en-tête X-Code).
// Le site les passe au Worker « survie-gifi » pour des lectures seulement, et ne renvoie que ce
// qu'il faut à la page : jamais la clé playit, le jeton du relais ni l'identifiant des PC.

// Un code d'accès s'écrit comme dans l'appli (ABCD-EFGH-JKMN) : capitales, chiffres et tirets.
const codeAcces = (s) => {
  const c = String(s || "").trim().toUpperCase();
  return /^[0-9A-Z-]{4,40}$/.test(c) ? c : null;
};

// Une lecture sur le Worker des serveurs, avec ce code. Lève { statut, corps } si elle échoue.
async function lire(env, code, chemin, brut) {
  const r = await env.JEU.fetch(new Request("https://survie-gifi" + chemin, { headers: { "X-Code": code } }));
  if (brut && r.ok) return r;
  const corps = await r.json().catch(() => null);
  if (!r.ok) throw { statut: r.status, corps };
  return corps;
}

// Un fichier du monde (rangé gzippé par son sha256 dans R2), en texte ; null s'il manque.
async function fichierTexte(env, code, h) {
  if (!/^[0-9a-f]{64}$/.test(h || "")) return null;
  try {
    const r = await lire(env, code, "/objet/" + h, true);
    return await new Response(r.body.pipeThrough(new DecompressionStream("gzip"))).text();
  } catch (e) {
    return null;
  }
}
async function fichierJson(env, code, h) {
  const t = await fichierTexte(env, code, h);
  try { return t == null ? null : JSON.parse(t); } catch (e) { return null; }
}

const texte = (v, n) => (typeof v === "string" ? v.slice(0, n) : null);
const nombre = (v) => (Number.isFinite(v) ? v : null);

// Ce que la page montre d'un serveur : nom, jeu, adresses, qui héberge, qui veut jouer, et les
// dernières générations du monde (qui l'a envoyé et quand : de quoi dire qui a hébergé).
async function apiServeur(env, code) {
  const [s, v, m] = await Promise.all([
    lire(env, code, "/serveur"),
    lire(env, code, "/etat"),
    lire(env, code, "/mondes").catch(() => ({ generations: [] })),
  ]);
  const a = s.adresses || {};
  const adresses = {};
  for (const k of ["java", "bedrock", "portBedrock", "console"]) if (typeof a[k] === "string" && a[k]) adresses[k] = a[k].slice(0, 120);
  if (a.nethernet) adresses.nethernet = true;
  const h = v.hebergeur;
  const c = h && h.passage && h.passage.candidat;
  return {
    id: s.id, nom: s.nom, jeu: s.jeu || "minecraft", adresses,
    maintenant: v.maintenant,
    generation: v.generation, majMonde: v.majMonde, parQui: texte(v.parQui, 40), majPersonnages: v.majPersonnages || 0,
    hebergeur: h ? {
      pseudo: texte(h.pseudo, 40), depuis: nombre(h.depuis), etat: texte(h.etat, 20),
      joueurs: Array.isArray(h.joueurs) ? h.joueurs.slice(0, 100).map((j) => texte(j, 40)) : [],
      passage: h.passage ? { depuis: nombre(h.passage.depuis), candidat: c ? texte(c.pseudo, 40) : null } : null,
    } : null,
    reserve: v.reserve ? { pseudo: texte(v.reserve.pseudo, 40), jusqua: nombre(v.reserve.jusqua) } : null,
    envies: (v.envies || []).slice(0, 20).map((e) => ({ pseudo: texte(e.pseudo, 16), quand: nombre(e.quand) })),
    generations: ((m && m.generations) || []).slice(0, 60).map((g) => ({ generation: g.generation, date: g.date, par: texte(g.par, 40) })),
  };
}

// Statistiques d'un joueur Minecraft (fichier stats/<uuid>.json du monde).
function resumeStats(j) {
  const p = (j && j.stats && j.stats["minecraft:custom"]) || {};
  const n = (k) => (Number.isFinite(p["minecraft:" + k]) ? p["minecraft:" + k] : 0);
  const tues = (j && j.stats && j.stats["minecraft:killed"]) || {};
  const cm = ["walk_one_cm", "sprint_one_cm", "crouch_one_cm", "swim_one_cm", "walk_on_water_one_cm", "walk_under_water_one_cm",
    "climb_one_cm", "fly_one_cm", "aviate_one_cm", "horse_one_cm", "boat_one_cm", "minecart_one_cm", "pig_one_cm", "strider_one_cm"]
    .reduce((t, k) => t + n(k), 0);
  return {
    secondes: Math.round((n("play_time") || n("play_one_minute")) / 20),   // en ticks (20 par seconde)
    morts: n("deaths"),
    creatures: n("mob_kills"),
    joueursTues: n("player_kills"),
    dragon: Number.isFinite(tues["minecraft:ender_dragon"]) ? tues["minecraft:ender_dragon"] : 0,
    km: Math.round(cm / 100000),
  };
}

// « 2027-01-10 21:15:00 +0100 » (usercache.json de Paper) → millisecondes, ou null.
function dateUsercache(s) {
  const m = /^(\d{4}-\d\d-\d\d) (\d\d:\d\d:\d\d) ([+-]\d\d)(\d\d)$/.exec(String(s || ""));
  if (!m) return null;
  const t = Date.parse(m[1] + "T" + m[2] + m[3] + ":" + m[4]);
  return Number.isFinite(t) ? t : null;
}

const JOUEURS_MAX = 40;   // fichiers de statistiques lus au plus (un appel chacun)

// Joueurs d'un monde Minecraft : ceux qui ont un fichier de statistiques, nommés d'après
// usercache.json. Paper y met l'expiration un mois après la dernière connexion : on en tire la
// dernière venue.
async function joueursMinecraft(env, code, fichiers) {
  const parMonde = {};
  for (const chemin of Object.keys(fichiers)) {
    const m = /^([^/]+)\/(?:players\/)?stats\/([0-9a-f-]{36})\.json$/i.exec(chemin);
    if (m) (parMonde[m[1]] = parMonde[m[1]] || []).push({ uuid: m[2].toLowerCase(), h: fichiers[chemin].h });
  }
  const monde = Object.keys(parMonde).sort((x, y) => parMonde[y].length - parMonde[x].length || (y === "world") - (x === "world"))[0];
  if (!monde) return [];
  const cache = fichiers["usercache.json"] ? await fichierJson(env, code, fichiers["usercache.json"].h) : null;
  const noms = {};
  for (const e of Array.isArray(cache) ? cache : []) {
    if (e && typeof e.uuid === "string" && typeof e.name === "string") {
      const fin = dateUsercache(e.expiresOn);
      noms[e.uuid.toLowerCase()] = { nom: e.name.slice(0, 40), derniere: fin ? fin - 30 * 86400000 : null };
    }
  }
  const liste = parMonde[monde]
    .filter((j) => j.uuid !== "00000000-0000-0000-0000-000000000000")
    .sort((x, y) => ((noms[y.uuid] || {}).derniere || 0) - ((noms[x.uuid] || {}).derniere || 0))
    .slice(0, JOUEURS_MAX);
  const stats = await Promise.all(liste.map((j) => fichierJson(env, code, j.h)));
  return liste.map((j, i) => {
    const n = noms[j.uuid];
    return {
      // Joueurs Bedrock (Floodgate) : uuid en 00000000-0000-0000-…, pseudo précédé d'un point.
      nom: n ? n.nom : null, uuid: j.uuid, bedrock: j.uuid.startsWith("00000000-0000-0000-"),
      derniere: n ? n.derniere : null,
      ...resumeStats(stats[i]),
    };
  }).filter((j) => j.nom);
}

// Joueurs d'une partie de Sons of the Forest : ceux dont le personnage est dans le dossier du
// serveur (ils l'ont hébergée), ceux qui l'ont rejointe sans l'héberger (route /personnages), et
// l'hôte de la dernière sauvegarde (partie.json).
async function joueursSotf(env, code, fichiers) {
  const partie = fichiers["partie.json"] ? await fichierJson(env, code, fichiers["partie.json"].h) : null;
  const venus = await lire(env, code, "/personnages").catch(() => ({ personnages: [] }));
  const joueurs = {};
  const ajouter = (pseudo, date, hote) => {
    if (typeof pseudo !== "string" || !pseudo.trim()) return;
    const k = pseudo.trim().toLowerCase();
    const j = joueurs[k] || (joueurs[k] = { nom: pseudo.trim().slice(0, 40), derniere: null, hote: false });
    if (Number.isFinite(date) && date > (j.derniere || 0)) j.derniere = date;
    if (hote) j.hote = true;
  };
  for (const chemin of Object.keys(fichiers)) {
    const m = /^personnages\/([^/]+)\.zip$/i.exec(chemin);
    if (m) ajouter(m[1], null, false);
  }
  for (const p of (venus && venus.personnages) || []) ajouter(p.pseudo, p.date, false);
  if (partie && partie.hote) ajouter(partie.hote, Date.parse(partie.date), true);
  return {
    joueurs: Object.values(joueurs).sort((x, y) => (y.derniere || 0) - (x.derniere || 0)),
    partie: partie ? { nom: texte(partie.nom, 80), hote: texte(partie.hote, 40), date: Date.parse(partie.date) || null } : null,
  };
}

// Les joueurs d'un serveur, lus dans la génération courante du monde. Gardés en cache par
// génération : une génération ne change plus une fois publiée.
async function apiJoueurs(env, code, ctx) {
  const s = await lire(env, code, "/serveur");
  const v = await lire(env, code, "/etat");
  const jeu = s.jeu || "minecraft";
  const cle = "https://cache.cloudex/joueurs/" + encodeURIComponent(s.id) + "/" + v.generation + "-" + (v.majPersonnages || 0);
  const cache = typeof caches !== "undefined" ? caches.default : null;
  if (cache) {
    const deja = await cache.match(cle);
    if (deja) return deja.json();
  }
  let resultat = { generation: v.generation, jeu, joueurs: [] };
  if (v.generation) {
    const m = await lire(env, code, "/monde");
    const fichiers = (m && m.fichiers) || {};
    if (jeu === "sotf") Object.assign(resultat, await joueursSotf(env, code, fichiers));
    else resultat.joueurs = await joueursMinecraft(env, code, fichiers);
  }
  if (cache) {
    const mise = cache.put(cle, new Response(JSON.stringify(resultat), { headers: { "Cache-Control": "max-age=604800" } }));
    if (ctx && ctx.waitUntil) ctx.waitUntil(mise); else await mise;
  }
  return resultat;
}

async function api(req, env, url, ctx) {
  if (req.method !== "GET") return json({ erreur: "methode" }, 405);
  if (!env.JEU) return json({ erreur: "indisponible" }, 503);
  if (env.LIMITE_TABLEAU) {
    const { success } = await env.LIMITE_TABLEAU.limit({ key: req.headers.get("CF-Connecting-IP") || "inconnue" });
    if (!success) return json({ erreur: "trop" }, 429);
  }
  const code = codeAcces(req.headers.get("X-Code"));
  if (!code) return json({ erreur: "code" }, 401);
  try {
    if (url.pathname === "/api/serveur") return json(await apiServeur(env, code), 200);
    if (url.pathname === "/api/joueurs") return json(await apiJoueurs(env, code, ctx), 200);
    return json({ erreur: "route" }, 404);
  } catch (e) {
    if (e && e.statut) {
      const c = e.corps || {};
      // Code inconnu, ou serveur supprimé par l'admin : la page le retire de sa liste.
      if (c.erreur === "supprime") return json({ erreur: "supprime", nom: texte(c.nom, 80) }, 410);
      if (e.statut === 401) return json({ erreur: "code" }, 401);
      return json({ erreur: "serveurs", statut: e.statut }, 502);
    }
    return json({ erreur: "serveurs" }, 502);
  }
}

export default {
  async fetch(req, env, ctx) {
    const url = new URL(req.url);
    if (url.pathname === "/telecharger") return telecharger(req, env);
    if (url.pathname.startsWith("/api/")) return api(req, env, url, ctx);
    if (req.method !== "GET" && req.method !== "HEAD") return new Response(null, { status: 405 });
    if (url.pathname === "/") return new Response(req.method === "HEAD" ? null : page, { headers: ENTETES_PAGE });
    if (url.pathname === "/serveurs") return new Response(req.method === "HEAD" ? null : pageServeurs, { headers: { ...ENTETES_PAGE, "X-Robots-Tag": "noindex" } });
    if (url.pathname === "/apercu.jpg") {
      return new Response(req.method === "HEAD" ? null : apercu, {
        headers: { "Content-Type": "image/jpeg", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" },
      });
    }
    if (url.pathname === "/index.html") return Response.redirect(url.origin + "/", 301);
    return new Response("Page introuvable.", { status: 404, headers: { "Content-Type": "text/plain; charset=utf-8" } });
  },
};
