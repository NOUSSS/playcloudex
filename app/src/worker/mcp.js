// Worker « cloudex-mcp » : un agent compatible MCP lit les mondes et l'état des serveurs d'un compte,
// et y construit s'il en a la permission (outils : mcp-outils.js).
//
// Compte : une phrase de 4 mots (mcp-mots.js) créée par l'appli, qui y range ses serveurs à chaque synchro.
// Un code changé par l'admin coupe l'accès à son serveur.
// Agent : OAuth 2.1 avec PKCE, client par inscription sans état (DCR, client_id « cx_… ») ou par document
// (CIMD, client_id https). La page /autoriser le montre et demande la phrase une fois.
// Tout est dans le Durable Object Gardien, en empreintes seulement : ni phrase, ni code, ni jeton en clair.
//
// Liaisons (deployer-mcp.ps1) : SEAU, COORD et JEU (seau, Coordinateur et routes /public/ de cloudex-serveurs),
// GARDIEN, LIMITE et LIMITE_OUTILS (débit), secret POIVRE (clé des empreintes : ne jamais le changer, tous
// les comptes en dépendent).
import { MOTS } from "./mcp-mots.js";
import { LOGOS, agentDe } from "./mcp-agents.js";
import { IMAGES, ICONES } from "./mcp-images.js";
import { lireBorne } from "./mcp-monde.js";
import { lireRegistre, normaliserCode, NOMS_JEU, listeOutils, appelerOutil, INSTRUCTIONS } from "./mcp-outils.js";

const VERSIONS_ANCIENNES = ["2025-11-25", "2025-06-18", "2025-03-26"];   // avec initialize
const VERSION_SANS_ETAT = "2026-07-28";                                   // sans initialize (_meta)
const VERSIONS = [VERSION_SANS_ETAT, ...VERSIONS_ANCIENNES];
const CLE_VERSION = "io.modelcontextprotocol/protocolVersion";
const CLE_SERVEUR = "io.modelcontextprotocol/serverInfo";
const SERVEUR = { name: "cloudex", title: "Cloudex", version: "1.0.0" };
// Nom, site et icône que l'agent peut afficher pour le connecteur (MCP 2025-11-25 et suivants).
const infoServeur = (o) => ({ ...SERVEUR, websiteUrl: o + "/", icons: [{ src: o + "/icone.png", mimeType: "image/png", sizes: ["256x256"] }] });
const DUREE_LISTES = 3600000;   // ms : les agents peuvent garder la liste des outils une heure

const DUREE_ACCES = 3600;                    // s, jeton d'accès
const DUREE_RENOUVELLEMENT = 90 * 86400;     // s, jeton de renouvellement (agent pas revenu : retiré)
const DUREE_CODE = 600000;                   // ms, code d'autorisation et ticket de la page
const GRACE_ROTATION = 120000;               // ms, ancien jeton de renouvellement encore accepté
const JETON_SERVI = 30 * 86400000;           // ms, ancien jeton de renouvellement encore reconnu
const APPLI_OUBLIEE = 180 * 86400000;        // ms, appli plus synchronisée : ses serveurs ne comptent plus
// Phrases fausses avant de bloquer : celles d'un réseau en une heure (lui seul est bloqué), et celles de tout
// le monde en 10 min (attaque depuis beaucoup de réseaux).
const ECHECS_RESEAU = 20;
const ECHECS_MAX = 1000;
const ECHECS_RESEAU_CONNU = 200;   // d'un réseau où le compte s'est déjà ouvert
const APPLIS_MAX = 50;              // PC gardés par compte, les derniers synchronisés
const RESEAUX_COMPTE = 8;   // réseaux gardés par compte (empreintes)
const AGENTS_MAX = 50;             // par compte ; au-delà, celui qui sert le moins récemment est retiré
const RENOUVELLEMENTS_JOUR = 500;  // par agent : un jeton d'accès dure une heure

// ------------------------------------------------------------------ outils communs

// L'adresse MCP de tous les Cloudex (commun.js) : elle lit chaque cloud par ses routes /commun/.
// Ce cloud y porte le nom de l'installation, ou COMMUN (deployer-mcp.ps1).
const ADRESSE_COMMUNE = "https://mcp.playcloudex.com";
const INSTALLATION = /^https:\/\/cloudex-agents\.([a-z0-9-]{1,63})\.workers\.dev$/;
const nomCommun = (env, o) => (INSTALLATION.exec(o) || [])[1] || env.COMMUN || null;

const octetsDe = (t) => new TextEncoder().encode(t);
const hex = (b) => [...new Uint8Array(b)].map((x) => x.toString(16).padStart(2, "0")).join("");
const b64url = (b) => btoa(String.fromCharCode(...new Uint8Array(b))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
function deB64url(t) {
  t = String(t).replace(/-/g, "+").replace(/_/g, "/");
  while (t.length % 4) t += "=";
  return Uint8Array.from(atob(t), (c) => c.charCodeAt(0));
}
export const sha256 = async (t) => hex(await crypto.subtle.digest("SHA-256", octetsDe(t)));
const aleatoire = (n) => b64url(crypto.getRandomValues(new Uint8Array(n)));

// Empreinte d'une phrase ou d'un code : HMAC avec le secret POIVRE (sans lui, deviner une phrase à
// partir de la base serait possible hors ligne).
const clesHmac = new Map();
async function empreinte(env, t) {
  let cle = clesHmac.get(env.POIVRE);
  if (!cle) {
    cle = await crypto.subtle.importKey("raw", octetsDe(env.POIVRE), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
    clesHmac.set(env.POIVRE, cle);
  }
  return hex(await crypto.subtle.sign("HMAC", cle, octetsDe(t)));
}

const h = (t) => String(t == null ? "" : t).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
export const ipDe = (requete) => requete.headers.get("CF-Connecting-IP") || "?";
// Réseau d'une IP (/24 en IPv4, /48 en IPv6) : une box ou un serveur loué en a toute une plage.
const reseauDe = (requete) => { const ip = ipDe(requete); return ip.includes(":") ? ip.split(":").slice(0, 3).join(":") : ip.split(".").slice(0, 3).join("."); };

export function json(corps, statut = 200, entetes = {}) {
  return new Response(JSON.stringify(corps), { status: statut, headers: { "Content-Type": "application/json; charset=utf-8", ...entetes } });
}
const SANS_CACHE = { "Cache-Control": "no-store", Pragma: "no-cache" };

// Limite de débit (liaison ratelimit) ; sans liaison (banc), pas de limite.
export async function limite(liaison, cle) {
  if (!liaison) return true;
  try { return (await liaison.limit({ key: cle })).success; } catch (e) { return true; }
}

function cors(reponse) {
  const r = new Response(reponse.body, reponse);
  r.headers.set("Access-Control-Allow-Origin", "*");
  r.headers.set("Access-Control-Allow-Methods", "GET, POST, DELETE, OPTIONS");
  r.headers.set("Access-Control-Allow-Headers", "Authorization, Content-Type, Accept, MCP-Protocol-Version, Mcp-Session-Id, Mcp-Method, Mcp-Name, Last-Event-ID");
  r.headers.set("Access-Control-Expose-Headers", "WWW-Authenticate, Mcp-Session-Id, MCP-Protocol-Version");
  r.headers.set("Access-Control-Max-Age", "86400");
  return r;
}

// ------------------------------------------------------------------ phrases de compte

const sansAccent = (t) => t.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();
const INDEX_MOTS = new Map(MOTS.map((m, i) => [sansAccent(m), i]));

function nouvellePhrase() {
  const mots = [], r = new Uint16Array(1), plafond = 65536 - (65536 % MOTS.length);
  while (mots.length < 4) {
    crypto.getRandomValues(r);
    if (r[0] < plafond) mots.push(MOTS[r[0] % MOTS.length]);   // sans biais
  }
  return mots;
}

// Phrase tapée (accents, majuscules, séparateurs libres ; « @cloudex-7f3k2p » à la fin : le cloud où
// elle vit, que l'appli ajoute à la copie) : { mots (forme de la liste), cle } ou { erreur }.
export function lirePhrase(texte) {
  const bouts = sansAccent(String(texte || "").slice(0, 300).replace(/@.*$/s, "")).split(/[^a-z]+/).filter(Boolean);
  if (bouts.length !== 4) return { erreur: "Il faut les 4 mots de ta phrase." };
  const inconnu = bouts.find((b) => !INDEX_MOTS.has(b));
  if (inconnu) return { erreur: "« " + inconnu.slice(0, 30) + " » n'est pas un mot des phrases de Cloudex. Vérifie l'orthographe." };
  return { mots: bouts.map((b) => MOTS[INDEX_MOTS.get(b)]), cle: bouts.join(" ") };
}
const empreintePhrase = (env, p) => empreinte(env, "phrase:" + p.cle);

// Le compte tel que cloudex-serveurs le connaît (X-Compte, empreintePhrase de canal.js) : ses permissions y tiennent. Chiffré avec
// POIVRE : l'empreinte seule laisserait retrouver la phrase hors ligne.
const cleBoite = async (env) => crypto.subtle.importKey("raw", await crypto.subtle.digest("SHA-256", octetsDe("boite:" + env.POIVRE)), "AES-GCM", false, ["encrypt", "decrypt"]);
async function fermerBoite(env, p) {
  const iv = crypto.getRandomValues(new Uint8Array(12));
  return b64url(iv) + "." + b64url(await crypto.subtle.encrypt({ name: "AES-GCM", iv }, await cleBoite(env), octetsDe(await sha256("cloudex-site:" + p.cle))));
}
async function ouvrirBoite(env, boite) {
  const [iv, corps] = String(boite || "").split(".");
  if (!corps) return null;
  try { return new TextDecoder().decode(await crypto.subtle.decrypt({ name: "AES-GCM", iv: deB64url(iv) }, await cleBoite(env), deB64url(corps))); } catch (e) { return null; }
}

// La phrase qui remplace celle-ci, tirée de la graine de l'appli : redemandée après une réponse perdue, c'est la même.
async function phraseSuivante(env, p, graine) {
  const h = await empreinte(env, "suivante:" + graine + ":" + p.cle), plafond = 65536 - (65536 % MOTS.length);
  return h.match(/.{4}/g).map((x) => parseInt(x, 16)).filter((n) => n < plafond).slice(0, 4).map((n) => MOTS[n % MOTS.length]);
}

// ------------------------------------------------------------------ serveurs d'un compte

// Empreinte du code actuel de chaque serveur du registre (refaite quand le registre change).
let empreintesCache = { registre: null, parId: null };
async function empreintesCodes(env, frais) {
  const registre = await lireRegistre(env, frais);
  if (empreintesCache.registre !== registre) {
    const parId = {};
    for (const [id, s] of Object.entries(registre.serveurs || {})) {
      const c = normaliserCode(s.code);
      if (c) parId[id] = await empreinte(env, "code:" + c);
    }
    empreintesCache = { registre, parId };
  }
  return { registre, empreintes: empreintesCache.parId };
}

// Codes envoyés par l'appli → { id: empreinte } des serveurs qu'ils ouvrent.
async function serveursDesCodes(env, codes) {
  const voulues = [];
  for (const code of (Array.isArray(codes) ? codes : []).slice(0, 200)) {
    const c = normaliserCode(code);
    if (c && c.length <= 64) voulues.push(await empreinte(env, "code:" + c));
  }
  if (!voulues.length) return {};
  const trouver = (empreintes) => {
    const r = {};
    for (const e of voulues) for (const [id, x] of Object.entries(empreintes)) if (x === e) r[id] = e;
    return r;
  };
  let r = trouver((await empreintesCodes(env)).empreintes);
  // Un code inconnu : le registre gardé (30 s) date peut-être d'avant un serveur créé ou un code changé.
  if (Object.keys(r).length < voulues.length) r = trouver((await empreintesCodes(env, true)).empreintes);
  return r;
}

// Serveurs que le compte peut lire : ceux de ses applis récentes dont le code n'a pas changé, sauf
// les exclus de l'agent ; dans l'ordre du registre.
function permisDe(compte, exclus, registre, empreintes) {
  const vus = new Set(), depuis = Date.now() - APPLI_OUBLIEE;
  for (const a of Object.values(compte.applis || {})) {
    if (!(a.quand > depuis)) continue;
    for (const [id, e] of Object.entries(a.serveurs || {})) if (empreintes[id] === e) vus.add(id);
  }
  const sans = new Set(exclus || []);
  return Object.keys(registre.serveurs || {}).filter((id) => vus.has(id) && !sans.has(id));
}

const decrireServeur = (registre, id) => {
  const s = registre.serveurs[id] || {};
  return { id, nom: s.nom || id, jeu: NOMS_JEU[s.jeu] ? s.jeu : "minecraft" };
};

export async function gardien(env, action, donnees) {
  const stub = env.GARDIEN.get(env.GARDIEN.idFromName("comptes"));
  const r = await stub.fetch("https://gardien/" + action, { method: "POST", body: JSON.stringify(donnees || {}) });
  return r.json();
}

// Ce que la page d'autorisation et le protocole demandent au compte ; l'adresse commune a le sien (commun.js).
const CE_CLOUD = {
  // { erreur (« trop » : trop d'essais) } ou { mots, serveurs } ; le ticket ouvre l'étape suivante de la page.
  async ouvrir(env, texte, reseau, ticket) {
    const p = lirePhrase(texte);
    if (p.erreur) return p;
    const r = await gardien(env, "lire", { phrase: await empreintePhrase(env, p), site: await fermerBoite(env, p), ticket, reseau });
    if (r.erreur) return { erreur: r.erreur === "trop" ? "trop" : "Cette phrase n'ouvre aucun compte. Vérifie-la dans Cloudex." };
    return { mots: p.mots, serveurs: await serveursLus(env, r.compte) };
  },
  async session(env, r) {
    const { registre, empreintes } = await empreintesCodes(env);
    const ids = permisDe(r.compte, r.agent.exclus, registre, empreintes);
    return { agent: r.agent, appeler: (nom, args) => appelerOutil({ env, ids, admin: false, compte: () => ouvrirBoite(env, r.compte.site), agent: r.agent.qui && r.agent.qui.nom, construire: r.agent.construire === true }, nom, args) };
  },
};
const TROP = "Trop d'essais en ce moment : réessaie dans quelques minutes.";
async function serveursLus(env, compte) {
  const { registre, empreintes } = await empreintesCodes(env);
  return permisDe(compte, [], registre, empreintes).map((id) => decrireServeur(registre, id));
}

// ------------------------------------------------------------------ clients OAuth (agents)

const BOUCLES = ["localhost", "127.0.0.1", "[::1]"];
const SCHEMAS_INTERDITS = ["javascript:", "data:", "file:", "blob:", "about:", "vbscript:", "ftp:", "ws:", "wss:", "filesystem:", "view-source:", "chrome:", "intent:", "mailto:", "tel:", "sms:",
  "microsoft-edge:", "googlechrome:", "googlechromes:", "firefox:", "opera:", "brave:", "search-ms:"];   // les derniers ouvrent un site

// Adresse de retour acceptable : https, http sur ce PC seulement, ou schéma d'une appli installée (« appli:/… »,
// sans adresse de site dedans), sans espace ni caractère de contrôle.
function retourValide(u) {
  if (typeof u !== "string" || u.length > 500 || /[\u0000-\u0020\u007f#]/.test(u)) return false;
  let x;
  try { x = new URL(u); } catch (e) { return false; }
  if (x.username || x.password) return false;
  if (x.protocol === "https:") return true;
  if (x.protocol === "http:") return BOUCLES.includes(x.hostname);
  let clair = u;
  try { for (let i = 0; i < 3; i++) clair = decodeURIComponent(clair); } catch (e) { return false; }
  return /^[a-z][a-z0-9+.-]*:\//i.test(u) && !/https?(:|%3a)/i.test(u) && !/https?:/i.test(clair) && !SCHEMAS_INTERDITS.includes(x.protocol) && !x.protocol.startsWith("ms-") && !x.protocol.startsWith("x-safari-");
}

// Retour demandé = retour enregistré ; sur ce PC, le port peut changer à chaque fois (RFC 8252).
function memeRetour(enregistre, demande) {
  if (enregistre === demande) return true;
  try {
    const a = new URL(enregistre), b = new URL(demande);
    return a.protocol === "http:" && b.protocol === "http:" && BOUCLES.includes(a.hostname) && a.hostname === b.hostname &&
      a.pathname === b.pathname && a.search === b.search;
  } catch (e) { return false; }
}

const nomPropre = (n) => String(n || "").replace(/[\p{Cc}\p{Cf}<>]/gu, "").trim().slice(0, 60);
const logoPropre = (l) => (typeof l === "string" && /^https:\/\//.test(l) && l.length < 400 ? l : null);

const FORMULAIRE_MAX = 65536, MCP_MAX = 1024 * 1024;   // octets d'un corps reçu
// Corps d'une réponse ou d'une requête en texte, ou null s'il dépasse max octets.
export async function texteBorne(r, max) {
  if (!r.body) return "";
  const o = await lireBorne(r.body, max);
  return o && new TextDecoder().decode(o);
}

// client_id → { id, nom, logo, retours, cimd } ou null.
const documentsClients = new Map();
async function clientDe(clientId) {
  if (typeof clientId !== "string" || !clientId || clientId.length > 4000) return null;
  if (clientId.startsWith("cx_")) {
    try {
      const d = JSON.parse(new TextDecoder().decode(deB64url(clientId.slice(3))));
      if (!d || !Array.isArray(d.r)) return null;
      return { id: clientId, nom: nomPropre(d.n), logo: logoPropre(d.l), retours: d.r.filter(retourValide), cimd: false };
    } catch (e) { return null; }
  }
  if (!/^https:\/\/[^/]+\/./.test(clientId)) return null;
  const c = documentsClients.get(clientId);
  if (c && c.jusqua > Date.now()) return c.client;
  let client = null;
  try {
    const u = new URL(clientId);
    if (!u.hash && !u.username && !u.password) {
      const r = await fetch(clientId, { headers: { Accept: "application/json" }, redirect: "manual", signal: AbortSignal.timeout(5000) });
      const taille = Number(r.headers.get("Content-Length") || 0);
      if (r.ok && taille < 20000) {
        const t = await texteBorne(r, 20000);
        const d = t != null ? JSON.parse(t) : null;
        if (d && d.client_id === clientId && Array.isArray(d.redirect_uris))
          client = { id: clientId, nom: nomPropre(d.client_name), logo: logoPropre(d.logo_uri), retours: d.redirect_uris.filter(retourValide), cimd: true };
      }
    }
  } catch (e) { client = null; }
  documentsClients.set(clientId, { jusqua: Date.now() + (client ? 3600000 : 60000), client });
  if (documentsClients.size > 200) documentsClients.delete(documentsClients.keys().next().value);
  return client;
}

const ressourceValide = (r, o) => r === o + "/mcp" || r === o || r === o + "/";

function metadonnees(chemin, o) {
  if (chemin === "/.well-known/oauth-protected-resource" || chemin === "/.well-known/oauth-protected-resource/mcp")
    return json({
      resource: o + "/mcp", authorization_servers: [o], scopes_supported: ["lecture"], bearer_methods_supported: ["header"],
      resource_name: "Cloudex", resource_documentation: o + "/",
    }, 200, { "Cache-Control": "public, max-age=3600" });
  if (chemin === "/.well-known/oauth-authorization-server" || chemin === "/.well-known/oauth-authorization-server/mcp")
    return json({
      issuer: o, authorization_endpoint: o + "/autoriser", token_endpoint: o + "/oauth/jeton",
      registration_endpoint: o + "/oauth/inscription", revocation_endpoint: o + "/oauth/revoquer",
      response_types_supported: ["code"], response_modes_supported: ["query"],
      grant_types_supported: ["authorization_code", "refresh_token"], code_challenge_methods_supported: ["S256"],
      token_endpoint_auth_methods_supported: ["none"], revocation_endpoint_auth_methods_supported: ["none"],
      scopes_supported: ["lecture"], client_id_metadata_document_supported: true,
      authorization_response_iss_parameter_supported: true, service_documentation: o + "/",
    }, 200, { "Cache-Control": "public, max-age=3600" });
  return json({ error: "not_found" }, 404);
}

// Inscription d'un client (RFC 7591), sans rien garder : le client_id porte nom, retours et logo.
async function inscription(requete, env) {
  if (!(await limite(env.LIMITE, "inscription:" + ipDe(requete)))) return json({ error: "slow_down", error_description: "Trop d'inscriptions : réessaie dans une minute." }, 429);
  let d;
  try { d = JSON.parse(await texteBorne(requete, FORMULAIRE_MAX)); } catch (e) { return json({ error: "invalid_client_metadata", error_description: "JSON attendu." }, 400); }
  const retours = d && Array.isArray(d.redirect_uris) ? d.redirect_uris : [];
  if (!retours.length || retours.length > 10 || !retours.every(retourValide))
    return json({ error: "invalid_redirect_uri", error_description: "Adresses de retour : https, http://localhost ou le schéma d'une appli, sans #." }, 400);
  const n = nomPropre(d.client_name), l = logoPropre(d.logo_uri);
  const client_id = "cx_" + b64url(octetsDe(JSON.stringify(l ? { n, r: retours, l } : { n, r: retours })));
  if (client_id.length > 4000) return json({ error: "invalid_client_metadata", error_description: "Trop long." }, 400);
  const r = {
    client_id, client_id_issued_at: Math.floor(Date.now() / 1000), client_name: n || undefined, redirect_uris: retours,
    token_endpoint_auth_method: "none", grant_types: ["authorization_code", "refresh_token"], response_types: ["code"], scope: "lecture",
  };
  if (l) r.logo_uri = l;
  return json(r, 201, SANS_CACHE);
}

// ------------------------------------------------------------------ pages (autorisation, accueil)

const CSS = `*{box-sizing:border-box}
html{background:#1d1b19}
body{margin:0;min-height:100vh;display:flex;flex-direction:column;background:#1d1b19;color:#f4f1ea;font-family:Archivo,'Segoe UI',system-ui,sans-serif;font-size:16px;font-variant-numeric:tabular-nums}
header{display:flex;align-items:center;gap:10px;height:68px;padding:0 40px;border-bottom:2px solid #3d3934;flex:none}
.dymo{background:#121110;color:#f4f1ea;font-stretch:125%;font-weight:800;font-size:17px;line-height:24px;padding:2px 10px;box-shadow:0 1px 2px rgba(0,0,0,.5)}
main{flex:1;display:flex;justify-content:center;padding:64px 40px}
.col{width:440px;max-width:100%;display:flex;flex-direction:column;gap:22px}
.logos{display:flex;align-items:center;gap:14px}
.logos svg,.logos img{flex:none}
.initiale{display:flex;align-items:center;justify-content:center;flex:none;border-radius:8px;background:#3d3934;color:#f4f1ea;font-weight:700;font-size:24px}
h1{margin:0;font-stretch:72%;font-weight:860;font-size:36px;line-height:1;overflow-wrap:anywhere}
.dom{margin:-12px 0 0;font-size:15px;color:#8f887e;overflow-wrap:anywhere}
form{display:flex;flex-direction:column;gap:14px;margin:0}
.champ-bloc{display:flex;flex-direction:column;gap:8px}
label{font-size:15px}
.rang{display:flex;gap:10px}
.champ{width:100%;min-width:0;height:48px;padding:0 14px;background:#242220;color:#f4f1ea;caret-color:#f0682a;border:2px solid #5e5850;border-radius:4px;font:inherit;font-size:18px}
.champ::placeholder{color:#8f887e}.champ:focus{outline:0;border-color:#f0682a}
.champ.faux{border-color:#ff7b6b}.champ.bon{border-color:#6cc28a}
.principal{height:48px;padding:0 22px;border-radius:4px;border:2px solid #f0682a;background:#f0682a;color:#141210;font:inherit;font-size:17px;cursor:pointer;flex:none}
.principal:hover{background:#f2835a}
.principal:focus-visible,.second:focus-visible{outline:2px solid #f4f1ea;outline-offset:2px}
.large{width:100%}
.second{display:inline-flex;align-items:center;height:40px;padding:0 16px;border-radius:4px;border:2px solid #5e5850;color:#f4f1ea;text-decoration:none;font-size:15px}
.second:hover{background:#322f2b;color:#f4f1ea}
.erreur{margin:0;font-size:15px;color:#ff7b6b}
.chemin{display:flex;align-items:center;flex-wrap:wrap;gap:8px;margin:0;font-size:15px;color:#b0a99e}.chemin i{width:7px;height:7px;border:solid #8f887e;border-width:2px 2px 0 0;transform:rotate(45deg)}
.gris{margin:0;font-size:16px;line-height:1.5;color:#b0a99e}
.liste{border:2px solid #3d3934;border-bottom:0;border-radius:4px;background:#242220;overflow:hidden}
.ligne{position:relative;display:flex;align-items:center;gap:12px;min-height:52px;padding:0 14px;border-bottom:2px solid #3d3934;cursor:pointer}
.ligne:hover{background:#322f2b}
.ligne input{position:absolute;opacity:0;width:1px;height:1px;margin:0}
.case{width:24px;height:24px;border-radius:4px;border:2px solid #5e5850;display:flex;align-items:center;justify-content:center;flex:none}
.case svg{visibility:hidden}
.ligne input:checked+.case{background:#f0682a;border-color:#f0682a}
.ligne input:checked+.case svg{visibility:visible}
.ligne input:focus-visible+.case{outline:2px solid #f4f1ea;outline-offset:2px}
.jeu{width:24px;height:24px;image-rendering:pixelated;flex:none}
.nom{font-size:17px;overflow-wrap:anywhere}
form:has(.liste):not(:has(input[name=serveur]:checked)) .principal{background:#3d3934;border-color:#3d3934;color:#8f887e;pointer-events:none}
.fait{display:flex;flex-direction:column;align-items:center;gap:16px;text-align:center}
.rond{width:56px;height:56px;border-radius:50%;background:#6cc28a;display:flex;align-items:center;justify-content:center}
code{display:block;padding:12px 14px;background:#242220;border:2px solid #3d3934;border-radius:4px;font-family:'Cascadia Mono',ui-monospace,Consolas,monospace;font-size:15px;overflow-wrap:anywhere}
a{color:#b0a99e}a:hover{color:#f4f1ea}
@media (max-width:600px){header{height:56px;padding:0 16px}main{padding:32px 16px}h1{font-size:30px}.rang{flex-direction:column}.principal{width:100%}}`;

const CSP = "default-src 'none'; style-src 'unsafe-inline' https://fonts.googleapis.com; font-src https://fonts.gstatic.com; img-src 'self' data: https:; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

const LOGO_CLOUDEX = (l, t) => `<svg aria-label="Cloudex" role="img" viewBox="58.5 33.5 149 202" width="${l}" height="${t}"><g transform="translate(128 128) rotate(-12) translate(-65.8 -103.4) scale(9.4)"><path fill="#b8471a" transform="translate(.5 .6)" d="M7 .75 13.25 5v14A2.25 2.25 0 0 1 11 21.25H3A2.25 2.25 0 0 1 .75 19V5Z"/><path fill="#f0682a" d="M7 .75 13.25 5v14A2.25 2.25 0 0 1 11 21.25H3A2.25 2.25 0 0 1 .75 19V5Z"/><circle cx="7" cy="6.7" r="3.45" fill="#141210"/><circle cx="7" cy="6.7" r="2.9" fill="#f4f1ea"/><circle cx="7" cy="6.7" r="2.25" fill="#4a8af0"/><path fill="#2f6bd0" d="M9.25 6.7A2.25 2.25 0 0 1 5.4 8.3 2.6 2.6 0 0 0 9.1 5.9a2.25 2.25 0 0 1 .15.8Z"/><circle cx="6.25" cy="5.95" r=".72" fill="#cfe2ff"/><g fill="#f4f1ea"><circle cx="5" cy="15.7" r="1.75"/><circle cx="7.1" cy="14.6" r="2.3"/><circle cx="9.2" cy="15.7" r="1.75"/><rect x="3.25" y="15.6" width="7.7" height="1.9" rx=".95"/></g></g></svg>`;
const LIEN = `<svg aria-hidden="true" viewBox="0 0 40 8" width="40" height="8"><path d="M2 4h36" stroke="#5e5850" stroke-width="2" stroke-dasharray="2 5" stroke-linecap="round"/></svg>`;
const COCHE = (t) => `<svg aria-hidden="true" viewBox="0 0 16 16" width="${t}" height="${t}"><path d="M3 8.5 6.5 12 13 4.5" fill="none" stroke="#141210" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/></svg>`;

function logoAgent(qui, t) {
  const l = qui.cle && LOGOS[qui.cle];
  if (l) return `<svg role="img" aria-label="${h(l.nom)}" viewBox="0 0 24 24" width="${t}" height="${t}"><path fill="${l.couleur}" d="${l.d}"/></svg>`;
  if (qui.logo) return `<img src="${h(qui.logo)}" alt="" width="${t}" height="${t}" referrerpolicy="no-referrer" style="border-radius:8px;object-fit:contain">`;
  return `<span class="initiale" aria-hidden="true" style="width:${t}px;height:${t}px">${h((qui.nom || "?").slice(0, 1).toUpperCase())}</span>`;
}

function page(titre, corps, { statut = 200, tete = "" } = {}) {
  const html = `<!doctype html>
<html lang="fr">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>${h(titre)}</title>
<link rel="icon" href="/favicon.ico" sizes="16x16 32x32 48x48">
<link rel="icon" type="image/png" href="/icone.png" sizes="256x256">
<link rel="apple-touch-icon" href="/icone.png">
<link rel="preconnect" href="https://fonts.googleapis.com">
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link href="https://fonts.googleapis.com/css2?family=Archivo:wdth,wght@62..125,400..900&display=swap" rel="stylesheet">
<style>${CSS}</style>${tete}
</head>
<body>
<header>${LOGO_CLOUDEX(20, 28)}<span class="dymo">Cloudex</span></header>
<main><div class="col">
${corps}
</div></main>
</body>
</html>`;
  return new Response(html, {
    status: statut,
    headers: {
      "Content-Type": "text/html; charset=utf-8", "Content-Security-Policy": CSP, "X-Frame-Options": "DENY",
      "Referrer-Policy": "no-referrer", "X-Content-Type-Options": "nosniff", ...SANS_CACHE,
    },
  });
}

const enTete = (qui) => `<div class="logos">${logoAgent(qui, 48)}${LIEN}${LOGO_CLOUDEX(36, 48)}</div>
<h1>Relier ${h(qui.nom)} à Cloudex</h1>
<p class="dom">${h(qui.domaine === "sur ce PC" ? "Sur ce PC" : qui.domaine)}</p>`;

const CHAMPS_DEMANDE = ["client_id", "redirect_uri", "state", "code_challenge", "code_challenge_method", "scope", "resource", "response_type"];
const caches = (demande) => CHAMPS_DEMANDE.filter((k) => demande[k]).map((k) => `<input type="hidden" name="${k}" value="${h(demande[k])}">`).join("");

// Où la phrase se trouve (Mon compte du site, poste.html).
const CHEMIN = `<p class="chemin">${LOGO_CLOUDEX(18, 24)}Cloudex<i></i>Mon compte<i></i>Sécurité</p>`;

function pagePhrase(qui, demande, { erreur, phrase } = {}) {
  return page("Relier " + qui.nom + " à Cloudex", `${enTete(qui)}
<form method="post" action="/autoriser">${caches(demande)}<input type="hidden" name="etape" value="phrase">
<div class="champ-bloc">
<label for="phrase">Ta phrase de compte</label>
<div class="rang"><input id="phrase" name="phrase" class="champ${erreur ? " faux" : ""}" placeholder="Ta phrase en entier" autocomplete="off" autocapitalize="none" spellcheck="false" autofocus required maxlength="200" value="${h(phrase || "")}"><button type="submit" class="principal">Continuer</button></div>
${CHEMIN}
${erreur ? `<p class="erreur" role="alert">${h(erreur)}</p>` : ""}
</div>
</form>`, { statut: erreur ? 400 : 200 });
}

function pageServeurs(qui, demande, ticket, mots, serveurs) {
  const lignes = serveurs.map((s) => `<label class="ligne"><input type="checkbox" name="serveur" value="${h(s.id)}" checked><span class="case">${COCHE(16)}</span><img class="jeu" src="/jeux/${s.jeu}.png" alt="${h(NOMS_JEU[s.jeu])}"><span class="nom">${h(s.nom)}</span></label>`).join("\n");
  const proposes = serveurs.map((s) => `<input type="hidden" name="propose" value="${h(s.id)}">`).join("");
  const liste = serveurs.length
    ? `<p class="gris">${h(qui.nom)} pourra lire ces serveurs, et ceux que tu ajouteras.</p>
<div class="liste">
${lignes}
</div>
<div class="liste"><label class="ligne"><input type="checkbox" name="construire" value="1" checked><span class="case">${COCHE(16)}</span><span class="nom">Construire, là où l'admin te le permet</span></label></div>`
    : `<p class="gris">Ce compte n'a encore aucun serveur : ouvre Cloudex sur ton PC, il y range les siens tout seul. ${h(qui.nom)} les verra dès qu'ils y seront, sans rien y changer.</p>`;
  return page("Relier " + qui.nom + " à Cloudex", `${enTete(qui)}
<form method="post" action="/autoriser">${caches(demande)}<input type="hidden" name="etape" value="serveurs"><input type="hidden" name="ticket" value="${h(ticket)}">${proposes}
<div class="champ-bloc">
<label for="phrase">Ta phrase de compte</label>
<input id="phrase" class="champ bon" value="${h(mots.join(" "))}" readonly tabindex="-1">
</div>
${liste}
<button type="submit" class="principal large">Autoriser</button>
</form>`);
}

function pageRelie(qui, adresse) {
  return page("C'est relié", `<div class="fait">
<div class="rond">${COCHE(28)}</div>
<h1>C'est relié</h1>
<p class="gris">Retour dans ${h(qui.nom)}…</p>
<a class="second" href="${h(adresse)}">Revenir à ${h(qui.nom)}</a>
</div>`, { tete: `\n<meta http-equiv="refresh" content="1;url=${h(adresse)}">` });
}

const pageErreur = (titre, texte) => page(titre, `<h1>${h(titre)}</h1>\n<p class="gris">${h(texte)}</p>`, { statut: 400 });

function pageAccueil(o) {
  return page("Cloudex pour les agents", `<div class="logos">${LOGO_CLOUDEX(36, 48)}</div>
<h1>Cloudex pour les agents</h1>
<p class="gris">Adresse du connecteur MCP, pour Claude, ChatGPT, Cursor ou tout agent compatible :</p>
<code>${h(o)}/mcp</code>
<p class="gris">L'agent demande ensuite ta phrase de compte :</p>
${CHEMIN}`);
}

// ------------------------------------------------------------------ autorisation (OAuth)

function urlRetour(retour, champs) {
  const u = new URL(retour);
  for (const [k, v] of Object.entries(champs)) if (v != null && v !== "") u.searchParams.set(k, v);
  return u.toString();
}

async function autoriser(requete, env, o, source) {
  const get = requete.method === "GET";
  if (!get && requete.method !== "POST") return new Response(null, { status: 405, headers: { Allow: "GET, POST" } });
  let params;
  if (get) params = new URL(requete.url).searchParams;
  else params = new URLSearchParams(await texteBorne(requete, FORMULAIRE_MAX) || "");
  const lire = (k) => { const v = params.get(k); return typeof v === "string" ? v.slice(0, 4000) : null; };

  // Agent et adresse de retour d'abord : s'ils sont faux, rien ne repart vers l'agent. Un document
  // client (https) se télécharge : borné par IP.
  if (/^https:/i.test(lire("client_id") || "") && !documentsClients.has(lire("client_id")) && !(await limite(env.LIMITE, "document:" + ipDe(requete))))
    return pageErreur("Trop d'essais d'un coup", "Attends une minute, puis relance la connexion depuis l'agent.");
  const client = await clientDe(lire("client_id"));
  if (!client) return pageErreur("Agent inconnu", "Son identifiant (client_id) manque ou n'est pas valable. Relance la connexion depuis l'agent.");
  let retour = lire("redirect_uri");
  if (!retour && client.retours.length === 1) retour = client.retours[0];
  if (!retour || !retourValide(retour) || !client.retours.some((r) => memeRetour(r, retour)))
    return pageErreur("Adresse de retour refusée", "L'agent demande à revenir à une adresse qu'il n'a pas déclarée. Relance la connexion depuis l'agent.");
  const state = lire("state");
  // Demande fautive : renvoyée à l'agent s'il est connu ou sur ce PC ; sinon une page, pour que Cloudex
  // ne serve pas à rediriger vers n'importe quel site (l'inscription est ouverte à tous, RFC 9700 §4.11.2).
  const qui = agentDe(client, retour);
  const versAgent = (champs) => (new URL(retour).protocol === "http:" || qui.cle
    ? Response.redirect(urlRetour(retour, { ...champs, state, iss: o }), 302)
    : pageErreur("Demande refusée", qui.nom + " a envoyé une demande de connexion incomplète (" + champs.error + "). Relance la connexion depuis l'agent."));
  if (lire("response_type") !== "code") return versAgent({ error: "unsupported_response_type" });
  const defi = lire("code_challenge");
  if (lire("code_challenge_method") !== "S256" || !/^[A-Za-z0-9_-]{43}$/.test(defi || ""))
    return versAgent({ error: "invalid_request", error_description: "PKCE (S256) obligatoire" });
  const ressource = lire("resource");
  if (ressource && !ressourceValide(ressource, o)) return versAgent({ error: "invalid_target" });
  if (!env.POIVRE) return pageErreur("Cloudex n'est pas prêt", "Le secret POIVRE de cloudex-mcp manque (deployer-mcp.ps1).");

  const demande = { client_id: client.id, redirect_uri: retour, state, code_challenge: defi, code_challenge_method: "S256", scope: lire("scope"), resource: ressource, response_type: "code" };
  if (get) return pagePhrase(qui, demande);
  if (!(await limite(env.LIMITE, "autoriser:" + ipDe(requete)))) return pagePhrase(qui, demande, { erreur: "Trop d'essais d'un coup : attends une minute." });

  if (lire("etape") === "serveurs") {
    const ticket = lire("ticket") || "";
    const coches = new Set(params.getAll("serveur"));
    const exclus = params.getAll("propose").filter((id) => !coches.has(id)).slice(0, 200);
    const code = aleatoire(32);
    const r = await gardien(env, "code", {
      ticket: await sha256(ticket), code: await sha256(code),
      donnees: { client: client.id, retour, defi, qui, exclus, construire: lire("construire") === "1", ressource: ressource || null },
    });
    if (r.erreur) return pagePhrase(qui, demande, { erreur: "Cette page a expiré : retape ta phrase." });
    return pageRelie(qui, urlRetour(retour, { code, state, iss: o }));
  }

  const ticket = aleatoire(24);
  const r = await source.ouvrir(env, lire("phrase"), reseauDe(requete), await sha256(ticket));
  if (r.erreur) return pagePhrase(qui, demande, { erreur: r.erreur === "trop" ? TROP : r.erreur, phrase: lire("phrase") });
  return pageServeurs(qui, demande, ticket, r.mots, r.serveurs);
}

async function lireFormulaire(requete) {
  const texte = await texteBorne(requete, FORMULAIRE_MAX) || "";
  if ((requete.headers.get("Content-Type") || "").includes("application/json")) {
    try { const d = JSON.parse(texte); return d && typeof d === "object" ? d : {}; } catch (e) { return {}; }
  }
  return Object.fromEntries(new URLSearchParams(texte));
}
const erreurOAuth = (code, description, statut = 400) => json({ error: code, error_description: description }, statut, SANS_CACHE);
const reponseJetons = (t) => json({ access_token: t.acces, token_type: "Bearer", expires_in: DUREE_ACCES, refresh_token: t.renouvellement, scope: "lecture" }, 200, SANS_CACHE);

async function routeJeton(requete, env, o) {
  if (!(await limite(env.LIMITE, "jeton:" + ipDe(requete)))) return erreurOAuth("slow_down", "Trop de demandes : réessaie dans une minute.", 429);
  const f = await lireFormulaire(requete);
  if (f.grant_type === "authorization_code") {
    if (typeof f.code !== "string" || typeof f.code_verifier !== "string") return erreurOAuth("invalid_request", "code et code_verifier sont obligatoires.");
    const r = await gardien(env, "prendre", { code: await sha256(f.code) });
    if (r.erreur) return erreurOAuth("invalid_grant", "Code inconnu, déjà utilisé ou expiré.");
    const c = r.code;
    if (f.client_id !== undefined && f.client_id !== c.client) return erreurOAuth("invalid_grant", "Ce code a été donné à un autre client.");
    if (f.redirect_uri !== undefined && f.redirect_uri !== c.retour) return erreurOAuth("invalid_grant", "redirect_uri différent de celui de l'autorisation.");
    if (!/^[A-Za-z0-9._~-]{43,128}$/.test(f.code_verifier) || b64url(await crypto.subtle.digest("SHA-256", octetsDe(f.code_verifier))) !== c.defi)
      return erreurOAuth("invalid_grant", "code_verifier ne correspond pas (PKCE).");
    if (f.resource && !ressourceValide(f.resource, o)) return erreurOAuth("invalid_target", "Ressource inconnue.");
    const t = await gardien(env, "agent", { compte: c.compte, client: c.client, qui: c.qui, exclus: c.exclus, construire: c.construire });
    if (t.erreur) return erreurOAuth("invalid_grant", "Ce compte n'existe plus.");
    return reponseJetons(t);
  }
  if (f.grant_type === "refresh_token") {
    if (typeof f.refresh_token !== "string") return erreurOAuth("invalid_request", "refresh_token est obligatoire.");
    const t = await gardien(env, "renouveler", { jeton: await sha256(f.refresh_token), client: typeof f.client_id === "string" ? f.client_id : null });
    if (t.erreur === "trop") return erreurOAuth("slow_down", "Trop de renouvellements : réessaie plus tard.", 429);
    if (t.erreur) return erreurOAuth("invalid_grant", "Jeton inconnu, expiré ou coupé : relie l'agent de nouveau.");
    return reponseJetons(t);
  }
  return erreurOAuth("unsupported_grant_type", "grant_type : authorization_code ou refresh_token.");
}

async function routeRevoquer(requete, env) {
  if (!(await limite(env.LIMITE, "revoquer:" + ipDe(requete)))) return erreurOAuth("slow_down", "Trop de demandes : réessaie dans une minute.", 429);
  const f = await lireFormulaire(requete);
  if (typeof f.token === "string" && f.token) await gardien(env, "revoquer", { jeton: await sha256(f.token) });
  return new Response(null, { status: 200, headers: SANS_CACHE });
}

// ------------------------------------------------------------------ MCP

// Jeton d'accès → { agent, appeler } (gardé 30 s : « Couper » prend effet en 30 s au plus).
const sessions = new Map();
async function sessionDe(requete, env, source) {
  const m = /^Bearer\s+(\S+)$/i.exec(requete.headers.get("Authorization") || "");
  if (!m) return null;
  const cle = await sha256(m[1]);
  const c = sessions.get(cle);
  if (c && c.jusqua > Date.now()) return c.session;
  sessions.delete(cle);
  // Un jeton pas encore gardé ici coûte un appel au Gardien (unique pour tous) : borné par IP.
  if (!(await limite(env.LIMITE_OUTILS, "jeton:" + ipDe(requete)))) return { trop: true };
  const r = await gardien(env, "jeton", { jeton: cle });
  if (r.erreur) return { invalide: true };
  const session = await source.session(env, r);
  sessions.set(cle, { jusqua: Math.min(Date.now() + 30000, r.expire), session });
  if (sessions.size > 500) sessions.delete(sessions.keys().next().value);
  return session;
}

function nonAutorise(o, invalide) {
  let defi = 'Bearer resource_metadata="' + o + '/.well-known/oauth-protected-resource/mcp", scope="lecture"';
  if (invalide) defi += ', error="invalid_token", error_description="Jeton inconnu ou expiré"';
  return json({ error: invalide ? "invalid_token" : "unauthorized", error_description: "Relie d'abord cet agent à ton compte Cloudex." }, 401, { "WWW-Authenticate": defi });
}

const rpcResultat = (id, result) => ({ jsonrpc: "2.0", id, result });
const rpcErreur = (id, code, message, data) => ({ jsonrpc: "2.0", id: id === undefined ? null : id, error: data === undefined ? { code, message } : { code, message, data } });

async function appelOutil(params, env, session) {
  if (typeof params.name !== "string") return { rpc: (id) => rpcErreur(id, -32602, "Nom d'outil manquant.") };
  if (!(await limite(env.LIMITE_OUTILS, "outils:" + session.agent.id)))
    return { content: [{ type: "text", text: "Trop de demandes d'un coup : attends une minute avant de continuer." }], isError: true };
  const r = await session.appeler(params.name, params.arguments);
  return r || { rpc: (id) => rpcErreur(id, -32602, "Outil inconnu : " + params.name) };
}

// Mcp-Name peut être en base64 (=?base64?…?=) pour les noms hors ASCII.
function nomEnTete(v) {
  const m = /^=\?base64\?(.*)\?=$/.exec(v || "");
  if (!m) return v;
  try { return new TextDecoder().decode(deB64url(m[1])); } catch (e) { return null; }
}

// Protocole 2026-07-28 : sans état, version et client dans _meta de chaque requête.
async function traiterSansEtat(m, params, version, requete, env, session) {
  if (version !== undefined && version !== VERSION_SANS_ETAT)
    return { statut: 400, corps: rpcErreur(m.id, -32022, "Version du protocole non prise en charge.", { supported: VERSIONS, requested: version }) };
  const entete = requete.headers.get("MCP-Protocol-Version"), methode = requete.headers.get("Mcp-Method");
  if ((entete && version !== undefined && entete !== version) || (methode && methode !== m.method))
    return { statut: 400, corps: rpcErreur(m.id, -32020, "Les en-têtes MCP ne correspondent pas au corps de la requête.") };
  const fini = (r) => ({ corps: rpcResultat(m.id, { resultType: "complete", ...r, _meta: { [CLE_SERVEUR]: infoServeur(new URL(requete.url).origin) } }) });
  const liste = (cle, valeurs) => fini({ [cle]: valeurs, ttlMs: DUREE_LISTES, cacheScope: "public" });
  switch (m.method) {
    case "server/discover":
      return fini({ supportedVersions: VERSIONS, capabilities: { tools: {} }, instructions: INSTRUCTIONS, ttlMs: DUREE_LISTES, cacheScope: "public" });
    case "ping": return fini({});
    case "tools/list": return liste("tools", listeOutils());
    case "resources/list": return liste("resources", []);
    case "resources/templates/list": return liste("resourceTemplates", []);
    case "prompts/list": return liste("prompts", []);
    case "tools/call": {
      const nom = requete.headers.get("Mcp-Name");
      if (nom && nomEnTete(nom) !== params.name) return { statut: 400, corps: rpcErreur(m.id, -32020, "L'en-tête Mcp-Name ne correspond pas à l'outil demandé.") };
      const r = await appelOutil(params, env, session);
      return r.rpc ? { corps: r.rpc(m.id) } : fini(r);
    }
    default: return { statut: 404, corps: rpcErreur(m.id, -32601, "Méthode inconnue : " + m.method) };
  }
}

// Protocoles 2025 : initialize puis requêtes ; aucune session à garder (tout est en lecture).
async function traiterAvecInit(m, params, requete, env, session) {
  const ok = (r) => ({ corps: rpcResultat(m.id, r) });
  switch (m.method) {
    case "initialize": {
      const version = VERSIONS_ANCIENNES.includes(params.protocolVersion) ? params.protocolVersion : VERSIONS_ANCIENNES[0];
      return ok({ protocolVersion: version, capabilities: { tools: { listChanged: false } }, serverInfo: infoServeur(new URL(requete.url).origin), instructions: INSTRUCTIONS });
    }
    case "ping": case "logging/setLevel": return ok({});
    case "tools/list": return ok({ tools: listeOutils() });
    case "resources/list": return ok({ resources: [] });
    case "resources/templates/list": return ok({ resourceTemplates: [] });
    case "prompts/list": return ok({ prompts: [] });
    case "tools/call": {
      const r = await appelOutil(params, env, session);
      return r.rpc ? { corps: r.rpc(m.id) } : ok(r);
    }
    default: return { corps: rpcErreur(m.id, -32601, "Méthode inconnue : " + m.method) };
  }
}

async function traiterMessage(m, requete, env, session) {
  if (!m || typeof m !== "object" || Array.isArray(m) || m.jsonrpc !== "2.0") return { statut: 400, corps: rpcErreur(m && m.id, -32600, "Requête JSON-RPC invalide.") };
  if (typeof m.method !== "string") return {};          // réponse du client à une requête : rien à faire
  if (!("id" in m)) return {};                          // notification (initialized, cancelled…)
  const params = m.params && typeof m.params === "object" && !Array.isArray(m.params) ? m.params : {};
  const meta = params._meta && typeof params._meta === "object" ? params._meta : null;
  const version = meta ? meta[CLE_VERSION] : undefined;
  if (version !== undefined || m.method === "server/discover") return traiterSansEtat(m, params, version, requete, env, session);
  return traiterAvecInit(m, params, requete, env, session);
}

async function routeMcp(requete, env, o, source) {
  if (requete.method !== "POST") return new Response(null, { status: 405, headers: { Allow: "POST, OPTIONS" } });
  const session = await sessionDe(requete, env, source);
  if (session && session.trop) return json(rpcErreur(null, -32000, "Trop d'appels : réessaie dans une minute."), 429, { "Retry-After": "60" });
  if (!session || session.invalide) return nonAutorise(o, !!session);
  let corps;
  try { corps = JSON.parse(await texteBorne(requete, MCP_MAX)); } catch (e) { return json(rpcErreur(null, -32700, "JSON illisible."), 400); }
  if (Array.isArray(corps)) {
    if (!corps.length || corps.length > 20) return json(rpcErreur(null, -32600, "Lot vide ou trop grand."), 400);
    const reponses = [];
    for (const m of corps) { const r = await traiterMessage(m, requete, env, session); if (r.corps) reponses.push(r.corps); }
    return reponses.length ? json(reponses) : new Response(null, { status: 202 });
  }
  const r = await traiterMessage(corps, requete, env, session);
  return r.corps ? json(r.corps, r.statut || 200) : new Response(null, { status: 202 });
}

// ------------------------------------------------------------------ API de l'appli (Mon compte)

// POST /compte/creer { appli, codes } ; /compte/synchro { phrase, appli, codes } ;
// /compte/retrouver, comme synchro, rend en plus les codes des serveurs (PC réinstallé), jamais aux agents ;
// /compte/couper { phrase, agent } ; /compte/quitter { phrase, appli } ; /compte/changer { phrase, graine, appli,
// codes } : une phrase neuve remplace l'ancienne. Réponse : phrase, adresse MCP, serveurs, agents.
async function reponseCompte(env, o, mots, r, avecCodes) {
  // Compte créé avant le premier serveur : R2 n'a pas encore de registre.
  const neuf = Object.values(r.compte.applis).every((a) => !Object.keys(a.serveurs).length);
  const { registre, empreintes } = await empreintesCodes(env).catch((e) => { if (neuf && e.registreAbsent) return { registre: { serveurs: {} }, empreintes: {} }; throw e; });
  const ids = permisDe(r.compte, [], registre, empreintes), chez = nomCommun(env, o);
  return json({
    phrase: mots.join(" "), mcp: (chez ? ADRESSE_COMMUNE : o) + "/mcp",
    ...(avecCodes ? { codes: ids.map((id) => registre.serveurs[id].code) } : {}),
    serveurs: ids.map((id) => decrireServeur(registre, id)),
    // Logos montrés à côté de « ajoute un connecteur » dans l'appli.
    exemples: ["claude", "chatgpt", "cursor"].map((k) => ({ nom: LOGOS[k].nom, logo: { couleur: LOGOS[k].couleur, d: LOGOS[k].d } })),
    agents: (r.agents || []).concat(chez ? await agentsCommuns(env, chez, r.compte) : []).map((a) => {
      const l = a.qui && a.qui.cle && LOGOS[a.qui.cle];
      const exclus = new Set(a.exclus || []);
      return {
        id: a.id, nom: a.qui.nom, domaine: a.qui.domaine, logo: l ? { couleur: l.couleur, d: l.d } : null, image: a.qui.logo || null,
        relie: a.cree, vu: a.vu, serveurs: ids.filter((id) => !exclus.has(id) && !exclus.has(id + "@" + chez)).length,
      };
    }),
  }, 200, SANS_CACHE);
}

// ------------------------------------------------------------------ adresse commune (commun.js)

// Ce que l'adresse commune garde pour lire ce compte, sans la phrase. La changer l'annule.
const jetonCommun = async (env, compte) => compte.id + "." + (await empreinte(env, "commun:" + compte.id + ":" + (compte.avant || "")));

async function appelerCommune(action, corps) {
  const r = await fetch(ADRESSE_COMMUNE + "/" + action, { method: "POST", body: JSON.stringify(corps), headers: { "Content-Type": "application/json" }, signal: AbortSignal.timeout(5000) });
  if (!r.ok) throw new Error("adresse commune : " + r.status);
  return JSON.parse(await texteBorne(r, MCP_MAX));
}
// Les agents reliés là-bas à ce compte. Pas de réponse : ceux d'ici seulement, le compte s'ouvre quand même.
async function agentsCommuns(env, chez, compte) {
  try {
    const { agents } = await appelerCommune("agents", { chez, jeton: await jetonCommun(env, compte) });
    return agents.map((a) => ({ ...a, id: "commun:" + a.id }));
  } catch (e) { console.error("agents de l'adresse commune", e && e.message); return []; }
}

// POST /commun/ouvrir { phrase, passe } ; /commun/serveurs { jeton } ; /commun/outil { jeton, nom, arguments, exclus, chez, agent, construire }.
const comptesCommuns = new Map();   // jeton → { jusqua, compte }, 30 s comme une session
async function routeCommun(action, requete, env, o) {
  if (!env.POIVRE) return json({ erreur: "indisponible" }, 503);
  let d;
  try { d = JSON.parse(await texteBorne(requete, MCP_MAX)); } catch (e) { d = null; }
  if (!d || typeof d !== "object") return json({ erreur: "illisible" }, 400);
  if (action === "ouvrir") {
    // Le réseau de la personne, demandé à l'adresse commune elle-même : dit par l'appelant, il laisserait essayer des phrases
    // sans limite ou bloquer le réseau d'un autre.
    const reseau = await appelerCommune("passe", { chez: nomCommun(env, o), passe: String(d.passe || "") }).then((r) => r.reseau, () => null), p = lirePhrase(d.phrase);
    if (typeof reseau !== "string" || !reseau) return json({ erreur: "passe" }, 403);
    if (!(await limite(env.LIMITE, "commun:" + reseau))) return json({ erreur: "trop" }, 429);
    if (p.erreur) return json({ erreur: "inconnue" }, 404);
    const r = await gardien(env, "lire", { phrase: await empreintePhrase(env, p), site: await fermerBoite(env, p), reseau });
    if (r.erreur) return json({ erreur: r.erreur }, r.erreur === "trop" ? 429 : 404);
    return json({ mots: p.mots, jeton: await jetonCommun(env, r.compte), serveurs: await serveursLus(env, r.compte) }, 200, SANS_CACHE);
  }
  const jeton = typeof d.jeton === "string" ? d.jeton.slice(0, 200) : "";
  let c = comptesCommuns.get(jeton);
  if (!c || c.jusqua < Date.now()) {
    if (!(await limite(env.LIMITE_OUTILS, "commun:" + jeton.split(".")[0]))) return json({ erreur: "trop" }, 429);
    const r = await gardien(env, "compte", { id: jeton.split(".")[0] });
    if (r.erreur || await jetonCommun(env, r.compte) !== jeton) return json({ erreur: "jeton" }, 401);
    c = { jusqua: Date.now() + 30000, compte: r.compte };
    comptesCommuns.set(jeton, c);
    if (comptesCommuns.size > 500) comptesCommuns.delete(comptesCommuns.keys().next().value);
  }
  if (action === "serveurs") return json({ serveurs: await serveursLus(env, c.compte) }, 200, SANS_CACHE);
  if (action !== "outil") return json({ erreur: "action" }, 404);
  if (!(await limite(env.LIMITE_OUTILS, "outils:commun:" + c.compte.id))) return json({ erreur: "trop" }, 429);
  const { registre, empreintes } = await empreintesCodes(env);
  const ids = permisDe(c.compte, Array.isArray(d.exclus) ? d.exclus : [], registre, empreintes);
  const r = await appelerOutil({ env, ids, admin: false, chez: typeof d.chez === "string" ? d.chez.slice(0, 80) : null,
    compte: () => ouvrirBoite(env, c.compte.site), agent: nomPropre(d.agent), construire: d.construire === true }, d.nom, d.arguments);
  return r ? json(r, 200, SANS_CACHE) : json({ erreur: "outil" }, 404);
}

// La clé d'admin, que seul le Worker des serveurs connaît : elle crée un compte avant le premier serveur.
async function estAdmin(requete, env) {
  const cle = requete.headers.get("x-admin");
  return !!cle && !!env.JEU && (await env.JEU.fetch(new Request("https://jeu/admin/serveurs", { headers: { "x-admin": cle } }))).ok;
}

const PC_ID = /^[0-9a-f]{64}$/;

async function routeCompte(action, requete, env, o) {
  if (!env.POIVRE) return json({ erreur: "Le secret POIVRE de cloudex-mcp manque." }, 500);
  if (!(await limite(env.LIMITE, "compte:" + ipDe(requete)))) return json({ erreur: "Trop d'appels : réessaie dans une minute." }, 429);
  let d;
  try { d = JSON.parse(await texteBorne(requete, FORMULAIRE_MAX)); } catch (e) { d = null; }
  if (!d || typeof d !== "object") return json({ erreur: "JSON attendu." }, 400);
  const appli = typeof d.appli === "string" && /^[A-Za-z0-9_-]{8,64}$/.test(d.appli) ? d.appli : null;
  if (["creer", "synchro", "retrouver", "quitter", "changer"].includes(action) && !appli) return json({ erreur: "Identifiant d'appli manquant." }, 400);

  if (action === "creer") {
    const serveurs = await serveursDesCodes(env, d.codes);
    if (!Object.keys(serveurs).length && !(await estAdmin(requete, env))) return json({ erreur: "Aucun code de serveur valable : rejoins d'abord un serveur." }, 403);
    for (let essai = 0; essai < 5; essai++) {
      const mots = nouvellePhrase();
      const neuve = { cle: mots.map(sansAccent).join(" ") };
      const r = await gardien(env, "creer", { phrase: await empreintePhrase(env, neuve), site: await fermerBoite(env, neuve), appli, serveurs });
      if (!r.erreur) return reponseCompte(env, o, mots, r);
    }
    return json({ erreur: "Impossible de créer le compte, réessaie." }, 500);
  }
  // { id } : la phrase chiffrée que ce PC a laissée (pc, dans synchro), seul lui sait la lire (Compte.cs).
  if (action === "reprendre") {
    const r = PC_ID.test(d.id || "") ? await gardien(env, "reprendre", { pc: await empreinte(env, "pc:" + d.id) }) : {};
    return r.boite ? json({ boite: r.boite }, 200, SANS_CACHE) : json({ erreur: "Ce PC n'a pas de compte ici." }, 404);
  }
  const p = lirePhrase(d.phrase);
  if (p.erreur) return json({ erreur: p.erreur }, 400);
  const phrase = await empreintePhrase(env, p), site = await fermerBoite(env, p);
  const pc = d.pc && PC_ID.test(d.pc.id || "") && /^[A-Za-z0-9+/=]{24,400}$/.test(d.pc.boite || "") ? { id: await empreinte(env, "pc:" + d.pc.id), boite: d.pc.boite } : null;
  let r;
  const reseau = reseauDe(requete);
  if (action === "synchro" || action === "retrouver") r = await gardien(env, action, { phrase, site, reseau, appli, pc, serveurs: await serveursDesCodes(env, d.codes) });
  // { chez, jeton } de ce compte, pour l'adresse commune (Compte.Relier).
  else if (action === "commun") r = await gardien(env, "lire", { phrase, reseau });
  else if (action === "couper") {
    const chez = nomCommun(env, o), [, commun] = /^commun:(.+)$/.exec(String(d.agent || "")) || [];
    r = await gardien(env, "couper", { phrase, reseau, agent: String(d.agent || "") });
    if (!r.erreur && commun && chez) try { await appelerCommune("couper", { chez, jeton: await jetonCommun(env, r.compte), agent: commun }); }
    catch (e) { return json({ erreur: "Cet agent n'a pas pu être coupé. Réessaie dans un instant." }, 502); }
  }
  else if (action === "quitter") r = await gardien(env, "quitter", { phrase, reseau, appli });
  else if (action === "changer") {
    if (!/^[0-9a-f]{32}$/.test(d.graine || "")) return json({ erreur: "Graine manquante." }, 400);
    p.mots = await phraseSuivante(env, p, d.graine);
    const neuve = { cle: p.mots.map(sansAccent).join(" ") };
    r = await gardien(env, "changer", { phrase, reseau, appli, nouvelle: await empreintePhrase(env, neuve), site: await fermerBoite(env, neuve), serveurs: await serveursDesCodes(env, d.codes) });
    if (r.erreur === "existe") return json({ erreur: "Cette phrase est déjà prise. Réessaie." }, 409);
  } else return json({ erreur: "Action inconnue." }, 404);
  if (r.erreur === "trop") return json({ erreur: "Trop d'essais en ce moment : réessaie dans quelques minutes." }, 429);
  if (r.erreur) return json({ erreur: "Cette phrase n'ouvre aucun compte." }, 404);
  if (action === "quitter") return json({ ok: true }, 200, SANS_CACHE);
  if (action === "commun") return json({ chez: nomCommun(env, o), jeton: await jetonCommun(env, r.compte) }, 200, SANS_CACHE);
  return reponseCompte(env, o, p.mots, r, action === "retrouver" || action === "changer");
}

// ------------------------------------------------------------------ entrée du Worker

const imagesOctets = {};

// « autres » : les routes de ce Worker-ci ; sa réponse, ou rien.
export const entree = (source, autres) => ({
  async fetch(requete, env) {
    const url = new URL(requete.url), o = url.origin, chemin = url.pathname, post = requete.method === "POST";
    try {
      if (requete.method === "OPTIONS") return cors(new Response(null, { status: 204 }));
      if (chemin === "/mcp" || chemin === "/mcp/") return cors(env.CALCUL_A_PART
        // Offre gratuite : voir CALCUL_A_PART dans cloudex-serveurs.js. Un objet par jeton (256 au plus) : personne n'attend un autre.
        ? await (await objetCalcul(env, requete.headers.get("Authorization") || "")).fetch(requete)
        : await routeMcp(requete, env, o, source));
      if (chemin.startsWith("/.well-known/")) return cors(metadonnees(chemin, o));
      if (chemin === "/oauth/inscription" && post) return cors(await inscription(requete, env));
      if (chemin === "/oauth/jeton" && post) return cors(await routeJeton(requete, env, o));
      if (chemin === "/oauth/revoquer" && post) return cors(await routeRevoquer(requete, env));
      if (chemin === "/autoriser") return await autoriser(requete, env, o, source);
      const autre = post && await autres(chemin, requete, env, o);
      if (autre) return autre;
      const image = /^\/jeux\/([a-z]+)\.png$/.exec(chemin);
      if (image && Object.hasOwn(IMAGES, image[1])) {
        const octets = imagesOctets[image[1]] || (imagesOctets[image[1]] = deB64url(IMAGES[image[1]]));
        return new Response(octets, { headers: { "Content-Type": "image/png", "Cache-Control": "public, max-age=86400" } });
      }
      // Icône de Cloudex : lue aussi par les agents et les services d'icônes, depuis d'autres sites.
      if (Object.hasOwn(ICONES, chemin) && (requete.method === "GET" || requete.method === "HEAD")) {
        const octets = imagesOctets[chemin] || (imagesOctets[chemin] = deB64url(ICONES[chemin].base64));
        return new Response(requete.method === "HEAD" ? null : octets, { headers: {
          "Content-Type": ICONES[chemin].type, "Content-Length": String(octets.length), "Cache-Control": "public, max-age=86400",
          "Access-Control-Allow-Origin": "*", "Cross-Origin-Resource-Policy": "cross-origin", "X-Content-Type-Options": "nosniff",
        } });
      }
      if (chemin === "/" && requete.method === "GET") return pageAccueil(o);
      return json({ erreur: "Introuvable." }, 404);
    } catch (e) {
      if (e && e.registreAbsent) return json({ erreur: "La liste des serveurs n'est plus dans le cloud : l'admin peut la réparer depuis Cloudex." }, 503);
      console.error("cloudex-mcp " + chemin, e && e.stack || e);
      return json({ erreur: "Erreur interne." }, 500);
    }
  },
});

const objetCalcul = async (env, cle) => env.GARDIEN.get(env.GARDIEN.idFromName("calcul:" + (await sha256(cle)).slice(0, 2)));
export default entree(CE_CLOUD, async (chemin, requete, env, o) => {
  const [, famille, action] = /^\/(compte|commun)\/([a-z]+)$/.exec(chemin) || [];
  if (famille === "compte") return routeCompte(action, requete, env, o);
  if (famille !== "commun") return null;
  if (!env.CALCUL_A_PART || action !== "outil") return routeCommun(action, requete, env, o);
  const corps = await texteBorne(requete, MCP_MAX);
  return (await objetCalcul(env, (/"jeton":"([^"]+)"/.exec(corps) || [])[1] || "")).fetch("https://calcul/commun/outil", { method: "POST", body: corps });
});

// ------------------------------------------------------------------ Gardien (Durable Object)

// Un seul exemplaire (« comptes »). Clés : p:<empreinte phrase> → id du compte ; c:<id> → compte
// { id, cree, avant (empreinte de la phrase d'avant), site (fermerBoite ; absent tant que la phrase n'est pas revenue), applis: { <appli>: { quand, serveurs: { id: empreinte du code } } }, agents, reseaux } ;
// m:<PC> → { boite, compte, phrase (empreinte) } ; g:<id> → agent { id, compte, client, qui, exclus, construire, cree, vu } ; o:<code> code d'autorisation ; t:<ticket>
// page d'autorisation en cours ; a:<jeton> accès ; r:<jeton> renouvellement ; e:<réseau> dates de ses phrases
// fausses. Codes, tickets, jetons et réseaux : par leur empreinte.
export class Gardien {
  constructor(etat, env) {
    this.etat = etat;
    this.st = etat.storage;
    this.env = env;
    this.echecs = [];                 // dates des phrases fausses (tout le monde)
    this.alarmeVue = false;
  }

  // Phrases fausses de ce réseau depuis une heure. Rangées : l'objet peut s'endormir entre deux essais.
  async echecsDe(cle) {
    const maintenant = Date.now();
    if (this.echecs.length && this.echecs[0] < maintenant - 600000) this.echecs = this.echecs.filter((t) => t >= maintenant - 600000);
    return (((await this.st.get("e:" + cle)) || {}).dates || []).filter((t) => t >= maintenant - 3600000);
  }

  async compteDe(phrase, reseau, site) {
    reseau = String(reseau || "?");
    const cle = (await empreinte(this.env, "echecs:" + reseau)).slice(0, 24), rates = await this.echecsDe(cle);
    if (rates.length >= ECHECS_RESEAU_CONNU) return { erreur: "trop" };
    const id = typeof phrase === "string" && await this.st.get("p:" + phrase);
    const compte = id && await this.st.get("c:" + id);
    const lieu = compte && (await empreinte(this.env, "reseau:" + compte.id + ":" + reseau)).slice(0, 24), connu = compte && (compte.reseaux || []).includes(lieu);
    // Trop d'échecs, d'ici ou chez tout le monde : seul un compte déjà ouvert depuis ce réseau l'est encore. Bonne ou
    // fausse, toute autre phrase reçoit la même réponse.
    const trop = rates.length >= ECHECS_RESEAU || this.echecs.length >= ECHECS_MAX;
    if (!compte && (!trop || rates.length >= ECHECS_RESEAU)) {
      const maintenant = Date.now();
      if (!trop) this.echecs.push(maintenant);
      await this.st.put("e:" + cle, { dates: [...rates, maintenant], expire: maintenant + 3600000 });
    }
    if (trop && !connu) return { erreur: "trop" };
    if (!compte) return { erreur: "inconnue" };
    const sansBoite = site && !compte.site;
    if (sansBoite) compte.site = site;
    if (!connu) compte.reseaux = [...(compte.reseaux || []), lieu].slice(-RESEAUX_COMPTE);
    if (sansBoite || !connu) await this.st.put("c:" + compte.id, compte);
    return { compte, lieu };
  }

  async vue(compte) {
    const ids = compte.agents || [], agents = new Map();
    for (let i = 0; i < ids.length; i += 128) for (const [k, g] of await this.st.get(ids.slice(i, i + 128).map((id) => "g:" + id))) agents.set(k, g);
    return {
      compte: { id: compte.id, applis: compte.applis, avant: compte.avant },
      agents: ids.map((id) => agents.get("g:" + id)).filter(Boolean).map((g) => ({ id: g.id, qui: g.qui, exclus: g.exclus, cree: g.cree, vu: g.vu })),
    };
  }

  async jetons(agent) {
    const acces = "cxa_" + aleatoire(32), renouvellement = "cxr_" + aleatoire(32), maintenant = Date.now();
    await this.st.put({
      ["a:" + await sha256(acces)]: { agent, expire: maintenant + DUREE_ACCES * 1000 },
      ["r:" + await sha256(renouvellement)]: { agent, expire: maintenant + DUREE_RENOUVELLEMENT * 1000 },
    });
    return { acces, renouvellement };
  }

  // Un PC passé depuis dans un autre compte y reste.
  async oublierPcs(compte, pcs) {
    for (const id of pcs) if (((await this.st.get("m:" + id)) || {}).compte === compte) await this.st.delete("m:" + id);
  }

  async supprimerAgent(id) {
    const g = await this.st.get("g:" + id);
    if (!g) return;
    await this.st.delete("g:" + id);
    const c = await this.st.get("c:" + g.compte);
    if (c) { c.agents = (c.agents || []).filter((x) => x !== id); await this.st.put("c:" + c.id, c); }
    // Ses jetons restent jusqu'au ménage, mais sans agent ils ne valent plus rien.
  }

  async fetch(requete) {
    const url = new URL(requete.url);
    if (/^\/mcp\/?$/.test(url.pathname)) return routeMcp(requete, this.env, url.origin, CE_CLOUD);
    if (url.pathname === "/commun/outil") return routeCommun("outil", requete, this.env);
    if (!this.alarmeVue) {
      this.alarmeVue = true;
      if ((await this.st.getAlarm()) == null) await this.st.setAlarm(Date.now() + 86400000);
    }
    const action = url.pathname.slice(1);
    let d;
    try { d = await requete.json(); } catch (e) { d = {}; }
    return Response.json(await this.agir(action, d || {}));
  }

  async agir(action, d) {
    const maintenant = Date.now();
    switch (action) {
      case "creer": {
        if (await this.st.get("p:" + d.phrase)) return { erreur: "existe" };
        const compte = { id: aleatoire(12), cree: maintenant, site: d.site, applis: { [d.appli]: { quand: maintenant, serveurs: d.serveurs || {} } }, agents: [] };
        await this.st.put({ ["p:" + d.phrase]: compte.id, ["c:" + compte.id]: compte });
        return this.vue(compte);
      }
      case "synchro":
      case "retrouver": {
        const { compte, erreur } = await this.compteDe(d.phrase, d.reseau, d.site);
        if (erreur) return { erreur };
        // Retrouver : ce que cette appli avait rangé reste (même PC, liste de serveurs perdue).
        const avant = action === "retrouver" && compte.applis[d.appli] ? compte.applis[d.appli].serveurs : {};
        compte.applis[d.appli] = { quand: maintenant, serveurs: { ...avant, ...d.serveurs } };
        for (const vieille of Object.keys(compte.applis).sort((x, y) => compte.applis[y].quand - compte.applis[x].quand).slice(APPLIS_MAX)) delete compte.applis[vieille];
        let trop = [];
        if (d.pc) {
          const pcs = [...(compte.pcs || []).filter((x) => x !== d.pc.id), d.pc.id];
          trop = pcs.slice(0, -APPLIS_MAX);
          compte.pcs = pcs.slice(-APPLIS_MAX);
          await this.st.put("m:" + d.pc.id, { boite: d.pc.boite, compte: compte.id, phrase: d.phrase });
        }
        await this.st.put("c:" + compte.id, compte);
        await this.oublierPcs(compte.id, trop);
        return this.vue(compte);
      }
      // Phrase changée depuis (PC perdu) : celle de la boîte n'ouvre plus rien, le PC repart de zéro.
      case "reprendre": {
        const m = await this.st.get("m:" + d.pc);
        if (m && await this.st.get("p:" + m.phrase) === m.compte) return { boite: m.boite };
        if (m) await this.st.delete("m:" + d.pc);
        return {};
      }
      case "quitter": {
        const { compte, erreur } = await this.compteDe(d.phrase, d.reseau);
        if (erreur) return { erreur };
        if (compte.applis && compte.applis[d.appli]) { delete compte.applis[d.appli]; await this.st.put("c:" + compte.id, compte); }
        return { ok: true };
      }
      // Seule l'appli qui change la phrase reste, avec les serveurs de toutes : les autres et les agents n'entrent plus.
      case "changer": {
        const id = await this.st.get("p:" + d.nouvelle), deja = id && await this.st.get("c:" + id);
        if (deja) return deja.avant === d.phrase ? this.vue(deja) : { erreur: "existe" };
        const { compte, lieu, erreur } = await this.compteDe(d.phrase, d.reseau);
        if (erreur) return { erreur };
        const serveurs = Object.assign({}, ...Object.values(compte.applis || {}).sort((x, y) => x.quand - y.quand).map((a) => a.serveurs), d.serveurs);
        const neuf = { ...compte, avant: d.phrase, site: d.site, applis: { [d.appli]: { quand: maintenant, serveurs } }, agents: [], reseaux: [lieu], pcs: [] };
        await this.st.put({ ["p:" + d.nouvelle]: compte.id, ["c:" + compte.id]: neuf });
        await this.st.delete("p:" + d.phrase);
        for (const agent of compte.agents || []) await this.st.delete("g:" + agent);
        await this.oublierPcs(compte.id, compte.pcs || []);
        return this.vue(neuf);
      }
      case "couper": {
        const { compte, erreur } = await this.compteDe(d.phrase, d.reseau);
        if (erreur) return { erreur };
        if ((compte.agents || []).includes(d.agent)) await this.supprimerAgent(d.agent);
        return this.vue(await this.st.get("c:" + compte.id));
      }
      case "lire": {
        const { compte, erreur } = await this.compteDe(d.phrase, d.reseau, d.site);
        if (erreur) return { erreur };
        if (d.ticket) await this.st.put("t:" + d.ticket, { compte: compte.id, expire: maintenant + DUREE_CODE });
        return this.vue(compte);
      }
      case "compte": {
        const compte = d.id && await this.st.get("c:" + d.id);
        return compte ? { compte: { id: compte.id, applis: compte.applis, avant: compte.avant, site: compte.site } } : { erreur: "inconnue" };
      }
      case "code": {
        const t = await this.st.get("t:" + d.ticket);
        if (!t || !(t.expire > maintenant)) return { erreur: "ticket" };
        await this.st.delete("t:" + d.ticket);
        await this.st.put("o:" + d.code, { ...d.donnees, compte: t.compte, expire: maintenant + DUREE_CODE });
        return { ok: true };
      }
      case "prendre": {
        const c = await this.st.get("o:" + d.code);
        if (c) await this.st.delete("o:" + d.code);
        if (!c || !(c.expire > maintenant)) return { erreur: "code" };
        return { code: c };
      }
      case "agent": {
        let compte = await this.st.get("c:" + d.compte);
        if (!compte) return { erreur: "compte" };
        const deja = (await this.vue(compte)).agents.sort((x, y) => (x.vu || 0) - (y.vu || 0));
        for (const vieux of deja.slice(0, Math.max(0, deja.length - AGENTS_MAX + 1))) await this.supprimerAgent(vieux.id);
        compte = await this.st.get("c:" + d.compte);
        const g = { id: aleatoire(12), compte: compte.id, client: d.client, qui: d.qui, exclus: d.exclus || [], construire: d.construire === true, cree: maintenant, vu: maintenant };
        compte.agents = (compte.agents || []).concat(g.id);
        await this.st.put({ ["g:" + g.id]: g, ["c:" + compte.id]: compte });
        return this.jetons(g.id);
      }
      case "renouveler": {
        const cle = "r:" + d.jeton, r = await this.st.get(cle);
        if (!r || !(r.expire > maintenant)) return { erreur: "jeton" };
        // Un ancien jeton qui revient après ce délai : deux agents se le partagent, l'accès est coupé.
        if (r.utilise && maintenant - r.utilise > GRACE_ROTATION) { await this.supprimerAgent(r.agent); return { erreur: "jeton" }; }
        const g = await this.st.get("g:" + r.agent);
        if (!g || (d.client && d.client !== g.client)) return { erreur: "jeton" };
        const jour = Math.floor(maintenant / 86400000), n = g.renouveles && g.renouveles.jour === jour ? g.renouveles.n + 1 : 1;
        if (n > RENOUVELLEMENTS_JOUR) return { erreur: "trop" };
        g.renouveles = { jour, n };
        await this.st.put("g:" + g.id, g);
        // Rotation : l'ancien jeton vaut encore 2 min (réponse perdue en route), puis plus rien.
        if (!r.utilise) { r.utilise = maintenant; r.expire = Math.min(r.expire, maintenant + JETON_SERVI); await this.st.put(cle, r); }
        return this.jetons(g.id);
      }
      case "jeton": {
        const a = await this.st.get("a:" + d.jeton);
        if (!a || !(a.expire > maintenant)) return { erreur: "jeton" };
        const g = await this.st.get("g:" + a.agent);
        const compte = g && await this.st.get("c:" + g.compte);
        if (!compte) return { erreur: "jeton" };
        if (maintenant - (g.vu || 0) > 600000) { g.vu = maintenant; await this.st.put("g:" + g.id, g); }
        return { agent: { id: g.id, client: g.client, qui: g.qui, exclus: g.exclus || [], construire: g.construire === true }, compte: { id: compte.id, applis: compte.applis, site: compte.site }, expire: a.expire };
      }
      case "revoquer": {
        const a = await this.st.get("a:" + d.jeton);
        if (a) await this.st.delete("a:" + d.jeton);
        const r = await this.st.get("r:" + d.jeton);
        if (r) { await this.st.delete("r:" + d.jeton); await this.supprimerAgent(r.agent); }
        return { ok: true };
      }
      default: return { erreur: "action" };
    }
  }

  // Tout ce qui est rangé sous ce préfixe, par pages : jamais tout en mémoire.
  async *pages(prefixe) {
    for (let apres; ;) {
      const page = [...(await this.st.list({ prefix: prefixe, limit: 1000, ...(apres ? { startAfter: apres } : {}) }))];
      if (page.length) yield page;
      if (page.length < 1000) return;
      apres = page[page.length - 1][0];
    }
  }

  // Ménage quotidien : jetons, codes et tickets expirés ; agents sans jeton de renouvellement vivant.
  async alarm() {
    const maintenant = Date.now();
    const vivants = new Set();
    for (const prefixe of ["a:", "r:", "o:", "t:", "e:"]) for await (const page of this.pages(prefixe)) {
      const morts = page.filter(([, v]) => !(v && v.expire > maintenant)).map(([k]) => k);
      for (let i = 0; i < morts.length; i += 128) await this.st.delete(morts.slice(i, i + 128));
      if (prefixe === "r:") for (const [, r] of page) if (r && r.expire > maintenant && !(maintenant - r.utilise > GRACE_ROTATION)) vivants.add(r.agent);
    }
    for (const g of (await this.st.list({ prefix: "g:" })).values())
      if (!vivants.has(g.id) && maintenant - g.cree > 86400000) await this.supprimerAgent(g.id);
    await this.st.setAlarm(maintenant + 86400000);
  }
}
