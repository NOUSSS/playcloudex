// Piloter les serveurs depuis le site : le lien permanent entre le site et les PC d'un compte. Une instance
// du Coordinateur par compte (« #compte:<h> »), à part de celles des serveurs.
//
//  PC  : wss://<Worker>/canal, avec X-Code (un de ses serveurs ; X-Admin tant qu'il n'y en a aucun) et X-Compte (empreinte de la phrase).
//  Site: cloudex-site relaie /api/canal et /api/compte/… ici par sa liaison (routes /site/…, CLE_SITE).
//
// Rien ici n'agit sur un serveur : les ordres vont au PC, qui les vérifie. Les WebSockets sont « en veille »
// (API Hibernation) : un lien ouvert ne coûte rien. Un déploiement les coupe, le PC et la page se
// reconnectent seuls.
//
// On AJOUTE des messages et des champs, on n'en renomme pas : une appli qui héberge reste en ancienne
// version.

export const COMPTE = "#compte:";
const SESSION = 180 * 24 * 3600 * 1000;   // durée d'une connexion au site
const TICKET = 2 * 60 * 1000;
const VISITE = 3600 * 1000;               // dernière visite d'une connexion : notée une fois par heure au plus
const SESSIONS_MAX = 20, PCS_MAX = 20;
const PC_OUBLIE = 90 * 24 * 3600 * 1000;  // PC jamais revu : retiré de la liste
const PARTIS = ["quitte", "extinction", "session", "veille", "maj", "groupe"];   // pourquoi un PC ne répond plus, dit par lui juste avant
const MUET = 110 * 1000;                  // le PC envoie « ping » toutes les 45 s
const BONJOURS_MAX = 30, BONJOURS_DUREE = 10 * 60 * 1000;   // par lien : l'appli le redit quand ses serveurs changent
const PHRASES_FAUSSES = 20, FAUSSES_DUREE = 3600 * 1000, RESEAUX_MAX = 200;   // phrases fausses différentes, par réseau et par heure
const ORDRE_MAX = 64 * 1024, MESSAGE_MAX = 512 * 1024;

// Les ordres que le site peut donner. Tout le reste est refusé ici, et une deuxième fois par le PC.
// sansServeur : l'ordre ne vise pas un serveur du compte.
const ORDRES = {
  heberger: {}, arreter: {}, passer: {}, annulerPassage: {}, prendre: {}, renoncer: {}, commande: {}, laisserTourner: {},
  // Créer et régler (CanalGestion.cs). creer porte ses choix sous « serveur » : « id » et « nom » sont déjà pris par l'ordre.
  reglagesLire: {}, reglagesChanger: {}, bedrock: {}, retours: {}, consolesLire: {}, consolesOuvrir: {}, consolesAnnuler: {}, arretVide: {}, sauvegardesLire: {}, sauvegardeRevenir: {}, reparer: {}, serveurSupprimer: {},
  creationInfos: { sansServeur: true }, creer: { sansServeur: true }, creerAnnuler: { sansServeur: true },
  // Premier hébergement et compte (CanalPoste.cs).
  parefeu: {}, boxRevoir: {}, boxOuvrir: {}, boxAnnuler: {}, boxPasser: {}, diagnostic: {}, inviter: { sansServeur: true },
  pseudo: { sansServeur: true }, distance: { sansServeur: true }, codeAjouter: { sansServeur: true }, compteLire: { sansServeur: true }, compteRejoindre: { sansServeur: true }, compteCouper: { sansServeur: true },
  phraseMontrer: { sansServeur: true }, phraseChanger: { sansServeur: true }, adminsLire: { sansServeur: true }, adminRetirer: { sansServeur: true }, lienChanger: { sansServeur: true },
  ticketAppareil: { sansServeur: true }, stockageLire: { sansServeur: true }, stockageJours: { sansServeur: true }, stockageReconnecter: { sansServeur: true }, stockageVider: { sansServeur: true },
  placeLire: { sansServeur: true }, placeLiberer: { sansServeur: true },
  ouvrirIci: { sansServeur: true },
  // Son propre cloud (Groupes.cs) : le PC s'y relance, cette page le perd.
  creerChezMoi: { sansServeur: true },
  // Permissions (Droits.cs), pour l'admin.
  droitsLire: {}, droitsChanger: {},
  joueursLire: {}, joueurGerer: {},   // CanalJoueurs.cs
  // Mods et plugins (CanalMods.cs, PackJoueur.cs).
  modsLire: {}, modsChanger: {}, packInstaller: {}, logicielChanger: {}, modpackChanger: {},
  memeJoueur: {},   // MemeJoueur.cs
};

export const json = (o, statut = 200) => new Response(JSON.stringify(o), { status: statut, headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" } });
const court = (v, n) => (typeof v === "string" ? v.slice(0, n) : "");
export const hex = (b) => [...new Uint8Array(b)].map((x) => x.toString(16).padStart(2, "0")).join("");
const sha = async (t) => hex(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(t)));
const hasard = () => hex(crypto.getRandomValues(new Uint8Array(32)));

// Les 4 mots de la phrase, comme les lit cloudex-mcp (lirePhrase), en une empreinte. L'appli fait le même
// calcul (Canal.cs) : un PC ne donne la phrase elle-même qu'après un oui sur ce PC (phraseMontrer), sans que rien ne la garde ici.
export async function empreintePhrase(texte) {
  const mots = String(texte || "").slice(0, 300).replace(/@.*$/s, "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().split(/[^a-z]+/).filter(Boolean);
  return mots.length === 4 ? sha("cloudex-site:" + mots.join(" ")) : null;
}

// Nom de l'instance d'un compte : l'empreinte seule ne suffit pas à le retrouver sans CLE_SITE.
async function nomCompte(env, empreinte, cle = env.CLE_SITE) {
  if (!cle || !/^[0-9a-f]{64}$/.test(empreinte || "")) return null;
  return hex(await signer(env, "compte:" + empreinte, cle));
}
async function signer(env, texte, secret = env.CLE_SITE) {
  const cle = await crypto.subtle.importKey("raw", new TextEncoder().encode(secret), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  return crypto.subtle.sign("HMAC", cle, new TextEncoder().encode(texte));
}
// L'empreinte d'un compte, gardée chiffrée dans son instance : les permissions (X-Compte) se lisent alors PC éteints, sans que
// ce qui est rangé suffise à retrouver la phrase.
const cleSceau = async (env) => crypto.subtle.importKey("raw", await signer(env, "sceau"), "AES-GCM", false, ["encrypt", "decrypt"]);
async function sceller(env, empreinte) {
  const iv = crypto.getRandomValues(new Uint8Array(12));
  return hex(iv) + hex(await crypto.subtle.encrypt({ name: "AES-GCM", iv }, await cleSceau(env), new TextEncoder().encode(empreinte)));
}
async function desceller(env, sceau) {
  const o = Uint8Array.from(sceau.match(/../g), (x) => parseInt(x, 16));
  return new TextDecoder().decode(await crypto.subtle.decrypt({ name: "AES-GCM", iv: o.subarray(0, 12) }, await cleSceau(env), o.subarray(12)));
}
// null : pas de sceau, ou fait avec une CLE_SITE d'avant.
const ouvreSceau = async (env, sceau) => (sceau ? desceller(env, sceau).catch(() => null) : null);
const appelerCeNom = (env, h, chemin, init) => env.COORD.get(env.COORD.idFromName(COMPTE + h)).fetch(new Request("https://coordinateur/compte" + chemin, init));
// 421 : ce compte a changé de nom (retrouverCompte), la demande va au nouveau.
async function appeler(env, h, chemin, init) {
  const r = await appelerCeNom(env, h, chemin, init);
  return r.status === 421 ? appelerCeNom(env, (await r.json()).suite, chemin, init) : r;
}
const poster = (env, h, chemin, corps) => appeler(env, h, chemin, { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify(corps) });

// /canal : un PC se relie. Son code est déjà vérifié (en-tête X-Code, voir fetch).
export async function canalPc(req, env) {
  if ((req.headers.get("upgrade") || "").toLowerCase() !== "websocket") return json({ erreur: "websocket" }, 426);
  const h = await nomCompte(env, req.headers.get("x-compte"));
  if (!h) return json({ erreur: env.CLE_SITE ? "compte" : "indisponible" }, env.CLE_SITE ? 400 : 503);
  // Débit par connexion et par serveur (liaison du Worker, absente des bancs). Une appli coupée revient quelques fois par minute.
  if (env.LIMITE_PUBLIC) for (const cle of [req.headers.get("cf-connecting-ip"), await sha(req.headers.get("x-code") || "")])
    if (cle && !(await env.LIMITE_PUBLIC.limit({ key: "canal:" + cle })).success) return json({ erreur: "trop" }, 429);
  return appeler(env, h, "/pc", { headers: { upgrade: "websocket", "x-nom": h, "x-sceau": await sceller(env, req.headers.get("x-compte")) } });
}

// Le témoin de connexion du site : « <h>.<secret> ».
const lireSession = (v) => { const m = /^([0-9a-f]{64})\.([0-9a-f]{64})$/.exec(v || ""); return m ? { h: m[1], secret: m[2] } : null; };

// CLE_SITE renouvelée : tous les comptes changent de nom, et un navigateur connecté avant reste sur l'ancien, où plus aucun PC ne
// vient. L'identifiant du PC (« pcs ») n'est qu'une piste ; la preuve est que l'empreinte du nouveau compte redonne l'ancien nom avec
// la clé d'avant. Les connexions passent alors au nouveau, sans rien demander.
async function retrouverCompte(env, h, pcs, cleAvant) {
  if (!cleAvant) return false;
  for (const pc of pcs) for (const neuf of await (await poster(env, "pcs", "/pcs", { pc })).json()) {
    if (neuf === h) continue;
    const { sceau } = await (await poster(env, neuf, "/sceau", {})).json();
    if (await nomCompte(env, await ouvreSceau(env, sceau), cleAvant) !== h) continue;
    // Jamais par « poster » : deux demandes à la fois, et la deuxième enverrait le nouveau compte vers lui-même.
    const ancien = (chemin, corps) => appelerCeNom(env, h, chemin, { method: "POST", body: JSON.stringify(corps) });
    const r = await ancien("/sessions", {});
    if (r.status === 421) return true;   // une autre demande vient de le faire
    await poster(env, neuf, "/accueillir", { sessions: (await r.json()).sessions });   // d'abord : une coupure ici ne perd aucune connexion
    await ancien("/suite", { suite: neuf });
    return true;
  }
  return false;
}

// Les serveurs du compte derrière ce témoin, { relie: false } si la connexion n'est pas (ou plus) bonne.
export async function lireCompte(env, temoin, appareil, cleAvant) {
  const s = lireSession(temoin);
  if (!s) return { relie: false };
  const lire = async () => (await poster(env, s.h, "/lire", { secret: s.secret, appareil })).json();
  let { sceau, ...r } = await lire();
  if (cleAvant && r.relie && !(await ouvreSceau(env, sceau)) && await retrouverCompte(env, s.h, r.pcs.map((p) => p.pc), cleAvant).catch(() => false)) ({ sceau, ...r } = await lire());
  return r;
}

// Le code d'un serveur de ce compte, et l'empreinte du compte pour vérifier sa permission : { code, compte }, ou { erreur }.
export async function lireInvitation(env, temoin, id, cleAvant) {
  const s = lireSession(temoin);
  if (!s) return { erreur: "session" };
  const lire = async () => (await poster(env, s.h, "/invitation", { secret: s.secret, id })).json();
  let l = await lire(), compte = await ouvreSceau(env, l.sceau);
  if (l.pcs && !compte && await retrouverCompte(env, s.h, l.pcs, cleAvant).catch(() => false)) compte = await ouvreSceau(env, (l = await lire()).sceau);
  if (l.erreur) return { erreur: l.erreur };
  return compte ? { code: l.code, compte } : { erreur: "inconnu" };   // aucun PC relié depuis que le sceau ou la clé existe
}

const nomActuel = async (env, h) => (await (await appelerCeNom(env, h, "/nom", { method: "POST", body: "{}" })).json()).suite || h;

// Le navigateur d'une connexion au site, d'après son User-Agent : « Chrome sur Windows ». appli : la fenêtre Cloudex.
function lireAppareil(ua, appli) {
  const trouver = (l) => (l.find(([, r]) => r.test(ua)) || [])[0];
  const nom = appli ? "Cloudex" : trouver([["Edge", /Edg(A|iOS)?\//], ["Opera", /OPR\//], ["Samsung Internet", /SamsungBrowser\//], ["Firefox", /Firefox\/|FxiOS\//], ["Chrome", /Chrome\/|CriOS\//], ["Safari", /Safari\//]]);
  const sur = trouver([["iPhone", /iPhone/], ["iPad", /iPad/], ["Android", /Android/], ["Windows", /Windows/], ["Mac", /Macintosh/], ["Linux", /Linux/]]);
  if (!nom && !sur) return null;
  return { nom: (nom || "Navigateur") + (sur ? " sur " + sur : ""), logo: { iPhone: "apple", iPad: "apple", Mac: "apple", Android: "android", Windows: "windows", Linux: "linux" }[sur] || null };
}

// Les clés d'admin des PC (ADMIN_<…>) : { nom du PC, dernière fois }, dans le même objet que « fausses ».
export const noterAdmin = (env, id, nom) => poster(env, "admins", "/admins", { id, nom });
export const noterPc = (env, pc, h) => poster(env, "pcs", "/pcs", { pc, h });
export const lireAdmins = async (env) => (await poster(env, "admins", "/admins", {})).json();

// Routes /site/compte… et /site/canal (CLE_SITE déjà vérifiée par routesSite). reseau : la connexion du visiteur (prefixeIp).
export async function routesCompte(req, env, url, reseau) {
  const temoin = req.headers.get("x-session") || "", ua = (req.headers.get("x-appareil") || "").slice(0, 400);
  if (url.pathname === "/site/canal") {
    const s = lireSession(temoin);
    if (!s) return json({ erreur: "session" }, 401);
    return appeler(env, s.h, "/site", { headers: { upgrade: "websocket", "x-secret": s.secret } });
  }
  if (url.pathname === "/site/compte" && req.method === "GET") {
    const c = await lireCompte(env, temoin, lireAppareil(ua), req.headers.get("x-cle-avant")), ticket = req.headers.get("x-ticket");
    return json(ticket && c.relie ? { ...c, meme: await nomActuel(env, lireSession(temoin).h) === ticket } : c);   // le compte de ce ticket ?
  }
  if (url.pathname === "/site/compte/securite" && req.method === "GET") {
    const s = lireSession(temoin);
    return s ? poster(env, s.h, "/connexions", { secret: s.secret }) : json({ erreur: "session" }, 401);
  }
  if (req.method !== "POST") return json({ erreur: "methode" }, 405);
  if (url.pathname === "/site/compte/sortir") {
    const s = lireSession(temoin);
    return s ? poster(env, s.h, "/sortir", { secret: s.secret }) : json({ ok: true });
  }
  const corps = (await req.json().catch(() => null)) || {};
  if (url.pathname === "/site/compte/couper") {
    const s = lireSession(temoin);
    return s ? poster(env, s.h, "/couper", { secret: s.secret, id: corps.id }) : json({ erreur: "session" }, 401);
  }
  if (url.pathname !== "/site/compte/entrer") return json({ erreur: "route" }, 404);
  const appareil = lireAppareil(ua, corps.appli === true), avant = lireSession(temoin);
  if (avant) avant.h = await nomActuel(env, avant.h);
  const ici = (h) => ({ h, appareil, ...(avant && avant.h === h ? { avant: avant.secret } : {}) });   // déjà connecté à ce compte
  if (corps.ticket !== undefined) {
    const t = lireSession(corps.ticket);
    return t ? poster(env, t.h, "/entrer", { ticket: t.secret, ...ici(t.h) }) : json({ ok: false, erreur: "ticket" }, 403);
  }
  const empreinte = await empreintePhrase(corps.phrase);
  if (!empreinte) return json({ ok: false, erreur: "mots" }, 400);
  const h = await nomCompte(env, empreinte);
  if (!h) return json({ ok: false, erreur: "indisponible" }, 503);
  // Un même objet compte pour tous les comptes. Site d'avant, qui ne dit pas d'où vient le visiteur : sans limite.
  const fausses = { reseau: reseau && (await sha(env.CLE_SITE + ":" + reseau)).slice(0, 16), phrase: h.slice(0, 8) };
  if (reseau && (await (await poster(env, "fausses", "/fausses", fausses)).json()).trop) return json({ ok: false, erreur: "trop" }, 429);
  const r = await poster(env, h, "/entrer", ici(h));
  if (reseau && r.status === 403) await poster(env, "fausses", "/fausses", { ...fausses, rate: true });
  return r;
}

// ------------------------------------------------------------------ dans le Coordinateur

const siRegistreAbsent = (valeur) => (e) => { if (e && e.registreAbsent) return valeur; throw e; };

// noterPc : (pc, h), le compte où ce PC vient de se relier.
// L'instance d'un compte. « serveursDe » : (codes, frais) -> [{ id, code }] valables (frais : registre relu), donné par cloudex-serveurs.js, seul à lire le registre.
export class CompteSite {
  constructor(ctx, serveursDe, noterPc) {
    this.noterPc = noterPc;
    this.ctx = ctx;
    this.serveursDe = serveursDe;
    this.etats = new Map();     // pc -> dernier état reçu ; en mémoire : redemandé au PC après un sommeil
  }

  async charger() {
    if (!this.c) this.c = (await this.ctx.storage.get("compte")) || { pcs: {}, sessions: {}, tickets: {} };
    const t = Date.now();
    for (const [k, s] of Object.entries(this.c.sessions)) if (t > s.fin) delete this.c.sessions[k];
    for (const [k, fin] of Object.entries(this.c.tickets)) if (t > fin) delete this.c.tickets[k];
    for (const [k, p] of Object.entries(this.c.pcs)) if (t - p.vu > PC_OUBLIE && !this.prise(k)) delete this.c.pcs[k];
    return this.c;
  }
  sauver() { return this.ctx.storage.put("compte", this.c); }

  // Serveurs du compte : ceux dont un de ses PC a le code, tant que ce code est le bon. Relu à chaque
  // fois : l'admin qui change le code d'un serveur en retire l'accès ici aussi.
  async serveurs(frais) {
    const codes = new Set(Object.values(this.c.pcs).flatMap((p) => p.codes || []));
    return this.serveursDe([...codes], frais);
  }

  // La plus récente : une prise coupée net traîne encore dans getWebSockets un moment.
  prise(pc) {
    const l = this.ctx.getWebSockets("pc").map((w) => [w, w.deserializeAttachment() || {}]).filter(([, a]) => a.pc === pc);
    return l.length ? l.reduce((x, y) => (y[1].quand > x[1].quand ? y : x))[0] : undefined;
  }
  // PC éteint d'un coup : sa prise reste ouverte ici, mais il ne dit plus rien.
  ouvert(w) {
    if (!w) return false;
    const a = w.deserializeAttachment() || {}, ping = this.ctx.getWebSocketAutoResponseTimestamp(w);
    return Date.now() - Math.max(a.quand || 0, ping ? ping.getTime() : 0) < MUET;
  }
  pcs() {
    return Object.entries(this.c.pcs).sort((a, b) => b[1].vu - a[1].vu).map(([pc, p]) => {
      const prise = this.prise(pc), ouvert = !p.parti && this.ouvert(prise), ping = prise && this.ctx.getWebSocketAutoResponseTimestamp(prise);
      return { pc, vu: Math.max(p.vu, ping ? ping.getTime() : 0), parti: p.parti, nom: p.nom, pseudo: p.pseudo, pseudoPalworld: p.pseudoPalworld, version: p.version, ouvert, distance: p.distance, sait: p.sait, serveurs: p.ids || [], etat: ouvert ? this.etats.get(pc) || null : null };
    });
  }
  envoyer(w, m) { try { w.send(JSON.stringify(m)); return true; } catch (e) { return false; } }
  // Seulement aux pages dont la connexion au site vaut encore ; les autres sont fermées.
  pagesOuvertes() {
    return this.ctx.getWebSockets("site").filter((w) => {
      const bonne = Object.hasOwn(this.c.sessions, (w.deserializeAttachment() || {}).session || "");
      if (!bonne) try { w.close(4001, "session"); } catch (e) {}
      return bonne;
    });
  }
  // Une réponse ne va qu'à la page qui a donné l'ordre : elle peut porter la phrase. Un Cloudex d'avant la joint à compteLire,
  // sans rien demander sur le PC : elle s'arrête ici.
  repondre(m, pc) {
    const { phrase, ...reste } = m, permis = (this.c.pcs[pc]?.sait || []).includes("phraseMontrer");
    const pages = this.pagesOuvertes(), siennes = pages.filter((w) => { const a = w.deserializeAttachment() || {}; return (a.ordres || []).includes(m.n) || this.c.sessions[a.session].phrase === m.n; });
    for (const w of siennes.length ? siennes : pages) this.envoyer(w, { ...reste, ...(phrase !== undefined && permis && siennes.length ? { phrase } : {}), pc });
  }
  auxSites(m) { for (const w of this.pagesOuvertes()) this.envoyer(w, m); }

  // Une prise ouverte. « ping » reçoit « pong » sans réveiller l'objet.
  ouvrir(sorte, attache) {
    const [client, serveur] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(serveur, [sorte]);
    this.ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
    serveur.serializeAttachment({ sorte, quand: Date.now(), ...attache });
    return { serveur, reponse: new Response(null, { status: 101, webSocket: client }) };
  }

  // Phrases fausses par réseau : { reseau: { phrase: quand } }, en empreintes. La même phrase ne compte qu'une fois : une page
  // la redonne le temps que le PC arrive dans le compte.
  async fausses({ reseau, phrase, rate }) {
    const t = Date.now(), tout = this.rates || (this.rates = (await this.ctx.storage.get("fausses")) || {});
    for (const [r, l] of Object.entries(tout)) {
      for (const [p, quand] of Object.entries(l)) if (t - quand > FAUSSES_DUREE) delete l[p];
      if (!Object.keys(l).length) delete tout[r];
    }
    if (rate) {
      tout[reseau] = { ...tout[reseau], [phrase]: t };
      const dernier = (r) => Math.max(...Object.values(tout[r]));
      for (const r of Object.keys(tout).sort((x, y) => dernier(y) - dernier(x)).slice(RESEAUX_MAX)) delete tout[r];
      await this.ctx.storage.put("fausses", tout);
    }
    return json({ trop: Object.keys(tout[reseau] || {}).length >= PHRASES_FAUSSES });
  }

  async admins({ id, nom }) {
    const tout = (await this.ctx.storage.get("admins")) || {};
    if (id) {
      tout[id] = { nom: court(nom, 40) || (tout[id] && tout[id].nom) || null, vu: Date.now() };
      await this.ctx.storage.put("admins", tout);
    }
    return json(tout);
  }

  // Les comptes où un PC s'est relié, le dernier d'abord. Sans « h » : les lire.
  async comptesDuPc({ pc, h }) {
    const l = (await this.ctx.storage.get("pc:" + pc)) || [];
    if (!h || l[0] === h) return json(l);
    const neuf = [h, ...l.filter((x) => x !== h)].slice(0, 5);
    await this.ctx.storage.put("pc:" + pc, neuf);
    return json(neuf);
  }

  // Une connexion au site sert : quand, et depuis quoi (celles d'avant n'ont que leur fin).
  async visite(cle, appareil) {
    const s = this.c.sessions[cle], t = Date.now();
    if (s.appareil ? t - (s.vu || 0) < VISITE : !appareil) return;
    s.vu = t;
    s.appareil = s.appareil || appareil;
    await this.sauver();
  }
  // Jamais le témoin : un bout de son empreinte suffit à la désigner.
  connexions(ici) {
    const ouvertes = new Set(this.pagesOuvertes().map((w) => (w.deserializeAttachment() || {}).session));
    return Object.entries(this.c.sessions).map(([k, s]) => ({ id: k.slice(0, 16), nom: (s.appareil || {}).nom || null, logo: (s.appareil || {}).logo || null, vu: ouvertes.has(k) ? Date.now() : s.vu || s.fin - SESSION, ici: k === ici }))
      .sort((a, b) => b.ici - a.ici || b.vu - a.vu);
  }

  // La phrase a changé : plus rien n'entre par l'ancienne, ni navigateur ni PC. Pour toujours.
  async fermer(ws) {
    this.c = { ferme: true, pcs: {}, sessions: {}, tickets: {} };
    this.etats.clear();
    await this.sauver();
    this.pagesOuvertes();
    for (const w of this.ctx.getWebSockets("pc")) try { w.close(w === ws ? 1000 : 4005, "phrase"); } catch (e) {}
  }

  async fetch(req, url) {
    if (url.pathname === "/compte/admins") return this.admins(await req.json());
    if (url.pathname === "/compte/fausses") return this.fausses(await req.json());
    if (url.pathname === "/compte/pcs") return this.comptesDuPc(await req.json());
    const c = await this.charger(), t = Date.now(), chemin = url.pathname.slice("/compte".length);
    if (chemin === "/nom") return json({ suite: c.suite });
    // Ses connexions restent aussi ici : un Worker d'avant, remis en ligne, les retrouve.
    if (c.suite) return json({ suite: c.suite }, 421);
    if (chemin === "/pc" && c.ferme) return json({ erreur: "phrase" }, 410);
    if (chemin === "/pc") return this.ouvrir("pc", { h: req.headers.get("x-nom"), sceau: req.headers.get("x-sceau") }).reponse;
    if (chemin === "/site") {
      const cle = await sha(req.headers.get("x-secret") || "");
      if (!Object.hasOwn(c.sessions, cle)) return json({ erreur: "session" }, 401);
      await this.visite(cle);
      const { serveur, reponse } = this.ouvrir("site", { session: cle });
      this.envoyer(serveur, { t: "pcs", pcs: this.pcs() });
      // Chaque PC renvoie son état et sa console : l'objet a pu dormir depuis.
      for (const w of this.ctx.getWebSockets("pc")) this.envoyer(w, { t: "regarde", oui: true });
      return reponse;
    }
    const corps = await req.json().catch(() => ({}));
    if (chemin === "/connexions" || chemin === "/couper") {
      const cle = await sha(String(corps.secret));
      if (!Object.hasOwn(c.sessions, cle)) return json({ erreur: "session" }, 401);
      if (chemin === "/couper") {
        for (const k of Object.keys(c.sessions)) if (k !== cle && (corps.id === "autres" || k.slice(0, 16) === corps.id)) delete c.sessions[k];
        if (corps.id === "autres") c.coupees = t;
        c.tickets = {};   // l'un d'eux rouvrirait une connexion coupée
        await this.sauver();
      }
      return json({ ok: true, connexions: this.connexions(cle) });
    }
    if (chemin === "/sceau") return json({ sceau: c.ferme ? null : c.sceau });
    if (chemin === "/sessions") return json({ sessions: c.sessions });
    if (chemin === "/accueillir") {
      // Pas celles d'avant un « couper toutes les autres » : elles n'étaient pas dans la liste.
      const bonnes = Object.entries(corps.sessions).filter(([, s]) => s.fin - SESSION > (c.coupees || 0));
      if (!c.ferme) c.sessions = { ...Object.fromEntries(bonnes), ...c.sessions };
      await this.sauver();
      return json({ ok: true });
    }
    if (chemin === "/suite") {
      c.suite = corps.suite;
      await this.sauver();
      for (const w of this.ctx.getWebSockets("site")) try { w.close(4006, "suite"); } catch (e) {}   // la page se relie d'elle-même
      return json({ ok: true });
    }
    if (chemin === "/invitation") {
      if (!Object.hasOwn(c.sessions, await sha(String(corps.secret)))) return json({ erreur: "session" });
      const s = (await this.serveurs(true)).find((x) => x.id === corps.id);
      if (!s) return json({ erreur: "serveur" });
      return json({ code: s.code, sceau: c.sceau, pcs: Object.keys(c.pcs) });
    }
    if (chemin === "/lire" || chemin === "/sortir") {
      const cle = await sha(String(corps.secret));
      const bon = Object.hasOwn(c.sessions, cle);
      if (chemin === "/lire") {
        if (!bon) return json({ relie: false });
        await this.visite(cle, corps.appareil);
        // Registre effacé : la connexion au site reste bonne, sans serveur le temps qu'il soit refait.
        const serveurs = await this.serveurs().catch(siRegistreAbsent(null));
        return json({ relie: true, sceau: c.sceau, pseudo: this.pcs().map((p) => p.pseudo || p.pseudoPalworld).find(Boolean) || null, serveurs: (serveurs || []).map((s) => s.id), pcs: this.pcs(), ...(serveurs ? {} : { erreur: "registre" }) });
      }
      if (bon) {
        delete c.sessions[cle];
        await this.sauver();
        for (const w of this.ctx.getWebSockets("site")) if ((w.deserializeAttachment() || {}).session === cle) w.close(4001, "sortie");
      }
      return json({ ok: true });
    }
    if (chemin === "/entrer") {
      if (corps.ticket !== undefined) {
        const cle = await sha(String(corps.ticket));
        if (!Object.hasOwn(c.tickets, cle)) return json({ ok: false, erreur: "ticket" }, 403);
        delete c.tickets[cle];
      // Aucun PC relié avec cette phrase : une faute de frappe, ou un Cloudex pas encore à jour. Rien n'est gardé.
      } else if (c.ferme || !Object.keys(c.pcs).length) return json({ ok: false, erreur: "inconnu" }, 403);
      // Cloudex redonne un ticket à chaque ouverture : la même connexion continue, sans pousser dehors celle du téléphone.
      const deja = corps.avant && await sha(String(corps.avant));
      if (deja && Object.hasOwn(c.sessions, deja)) {
        c.sessions[deja] = { ...c.sessions[deja], fin: t + SESSION, vu: t, appareil: corps.appareil || c.sessions[deja].appareil };
        await this.sauver();
        return json({ ok: true, session: corps.h + "." + corps.avant, duree: SESSION / 1000 });
      }
      const secret = hasard(), sessions = Object.entries(c.sessions).sort((a, b) => a[1].fin - b[1].fin);
      for (const [k] of sessions.slice(0, Math.max(0, sessions.length - SESSIONS_MAX + 1))) delete c.sessions[k];
      c.sessions[await sha(secret)] = { fin: t + SESSION, vu: t, appareil: corps.appareil || null };
      await this.sauver();
      this.pagesOuvertes();
      return json({ ok: true, session: corps.h + "." + secret, duree: SESSION / 1000 });
    }
    return json({ erreur: "route" }, 404);
  }

  async message(ws, brut) {
    if (typeof brut !== "string" || brut.length > MESSAGE_MAX) return ws.close(1009, "trop long");
    let m;
    try { m = JSON.parse(brut); } catch (e) { return; }
    if (!m || typeof m !== "object" || Array.isArray(m)) return;
    await this.charger();
    if (this.c.ferme) return ws.close(4005, "phrase");
    const a = ws.deserializeAttachment() || {};
    return a.sorte === "pc" ? this.dePc(ws, a, m) : this.deSite(ws, a, m, brut.length);
  }

  async dePc(ws, a, m) {
    if (m.t === "bonjour") {
      const pc = /^[0-9a-f]{16,64}$/.test(m.pc || "") ? m.pc : null;
      if (!pc) return ws.close(4000, "pc");
      const dits = a.dits && Date.now() - a.dits.depuis < BONJOURS_DUREE ? a.dits : { depuis: Date.now(), n: 0 };
      if (++dits.n > BONJOURS_MAX) return ws.close(4008, "trop");
      // Ses connexions d'avant une coupure : elles ne sont plus ce PC, même tant qu'elles traînent.
      for (const w of this.ctx.getWebSockets("pc")) {
        const x = w.deserializeAttachment() || {};
        if (w === ws || x.pc !== pc) continue;
        w.serializeAttachment({ ...x, pc: null });
        try { w.close(4002, "remplacé"); } catch (e) {}
      }
      ws.serializeAttachment({ ...a, pc, dits, quand: Date.now() });
      const codes = (Array.isArray(m.codes) ? m.codes : []).filter((x) => typeof x === "string" && x.length <= 40).slice(0, 60);
      const valables = await this.serveursDe(codes, true).catch(siRegistreAbsent(null));   // un serveur peut être tout neuf
      // Registre effacé : aucun code ne se vérifie. Ceux déjà rangés restent, le PC se représentera.
      if (!valables) return ws.close(4003, "registre");
      if ((ws.deserializeAttachment() || {}).pc !== pc || this.c.ferme) return;   // parti, remplacé ou fermé pendant la vérification
      const neuf = { nom: court(m.nom, 40) || "PC", pseudo: court(m.pseudo, 40), pseudoPalworld: court(m.pseudoPalworld, 40), version: court(m.version, 20), vu: Date.now(),
        distance: typeof m.distance === "boolean" ? m.distance : undefined,   // lancement à distance ; absent : appli d'avant
        sait: (Array.isArray(m.sait) ? m.sait : []).filter((x) => typeof x === "string" && x.length <= 40).slice(0, 80), codes: valables.map((s) => s.code), ids: valables.map((s) => s.id) };
      this.c.pcs[pc] = neuf;
      if (a.sceau) this.c.sceau = a.sceau;
      const anciens = Object.entries(this.c.pcs).sort((x, y) => y[1].vu - x[1].vu).slice(PCS_MAX);
      for (const [k] of anciens) delete this.c.pcs[k];
      await this.sauver();
      await this.noterPc(pc, a.h).catch(() => {});
      this.auxSites({ t: "pcs", pcs: this.pcs() });
      this.envoyer(ws, { t: "regarde", oui: this.pagesOuvertes().length > 0 });
      return;
    }
    if (!a.pc) return;   // pas encore dit bonjour
    // Ce PC passe dans un autre compte : celui-ci n'y peut plus rien, et perd les serveurs qu'il apportait.
    if (m.t === "quitter") {
      if (m.phraseChangee === true) return this.fermer(ws);
      ws.serializeAttachment({ ...a, pc: null });
      delete this.c.pcs[a.pc];
      this.etats.delete(a.pc);
      await this.sauver();
      this.auxSites({ t: "pcs", pcs: this.pcs() });
      return ws.close(1000, "quitter");
    }
    if (m.t === "parti" && PARTIS.includes(m.raison) && this.c.pcs[a.pc]) {
      Object.assign(this.c.pcs[a.pc], { parti: m.raison, vu: Date.now() });
      this.etats.delete(a.pc);
      await this.sauver();
      return this.auxSites({ t: "pcs", pcs: this.pcs() });
    }
    if (this.c.pcs[a.pc]?.parti && (m.t === "etat" || m.t === "console")) return;   // envoyé juste avant de s'endormir
    if (m.t === "etat" && m.etat && typeof m.etat === "object") {
      this.etats.set(a.pc, m.etat);
      this.auxSites({ t: "etat", pc: a.pc, etat: m.etat });
    } else if (m.t === "console" && Array.isArray(m.lignes)) this.auxSites({ t: "console", pc: a.pc, debut: m.debut === true, lignes: m.lignes });
    else if (m.t === "reponse") this.repondre(m, a.pc);
    else if (m.t === "ticket") {
      const secret = hasard();
      if (Object.keys(this.c.tickets).length >= 10) this.c.tickets = {};
      this.c.tickets[await sha(secret)] = Date.now() + TICKET;
      await this.sauver();
      this.envoyer(ws, { t: "ticket", n: m.n, ticket: a.h + "." + secret });
    }
  }

  async deSite(ws, a, m, taille) {
    // Déconnecté depuis une autre page, ou connexion trop vieille.
    if (!Object.hasOwn(this.c.sessions, a.session)) return ws.close(4001, "session");
    if (m.t === "pcs") return this.envoyer(ws, { t: "pcs", pcs: this.pcs() });
    if (m.t !== "ordre" || typeof m.n !== "string" || !/^[0-9a-f-]{8,40}$/.test(m.n)) return;
    const refus = (erreur) => this.envoyer(ws, { t: "reponse", n: m.n, pc: m.pc, ok: false, erreur });
    if (!Object.hasOwn(ORDRES, m.nom) || taille > ORDRE_MAX) return refus("ordre");
    const pc = Object.hasOwn(this.c.pcs, m.pc) ? this.c.pcs[m.pc] : null;
    if (!pc) return refus("pc");
    if (!pc.sait.includes(m.nom)) return refus("version");
    if (!ORDRES[m.nom].sansServeur) {
      // Un serveur que CE PC connaît, avec un code toujours bon.
      const siens = await this.serveursDe(pc.codes).catch(siRegistreAbsent(null));
      if (!siens) return refus("registre");
      if (!siens.some((s) => s.id === m.id)) return refus("serveur");
    }
    const prise = this.prise(m.pc);
    const avant = ws.deserializeAttachment() || a;   // relu : un autre ordre a pu passer pendant l'attente
    ws.serializeAttachment({ ...avant, ordres: [...(avant.ordres || []), m.n].slice(-10) });
    // Le temps d'aller dire oui sur le PC, un téléphone se verrouille et la page rouvre une autre prise.
    if (m.nom.startsWith("phrase")) { this.c.sessions[a.session].phrase = m.n; await this.sauver(); }
    if (pc.parti || !this.ouvert(prise) || !this.envoyer(prise, m)) return refus("ferme");
  }

  fermee(ws) {
    const a = ws.deserializeAttachment() || {};
    if (a.sorte === "site") {
      if (!this.ctx.getWebSockets("site").some((w) => w !== ws)) for (const w of this.ctx.getWebSockets("pc")) this.envoyer(w, { t: "regarde", oui: false });
      return;
    }
    // Remplacé par une connexion plus récente du même PC : il est toujours là.
    if (!a.pc || this.ctx.getWebSockets("pc").some((w) => w !== ws && (w.deserializeAttachment() || {}).pc === a.pc)) return;
    this.etats.delete(a.pc);
    return this.charger().then(async () => {
      const p = this.c.pcs[a.pc];
      const ping = this.ctx.getWebSocketAutoResponseTimestamp(ws);
      // Une prise morte se ferme parfois des heures après : son dernier signe de vie, pas maintenant.
      if (p && !p.parti) { p.vu = Math.max(p.vu, a.quand || 0, ping ? ping.getTime() : 0); await this.sauver(); }
      this.auxSites({ t: "pcs", pcs: this.pcs().map((p) => (p.pc === a.pc ? { ...p, ouvert: false, etat: null } : p)) });
    });
  }
}

// Le lien du plugin Cloudex de l'hôte (Ia.java), dans le Coordinateur du serveur : par lui, l'agent d'un joueur (mcp-outils.js) voit
// le monde en direct et y construit. Le jeton de la place prouve que c'est bien celui qui héberge.
const DELAI_JEU = 90 * 1000;   // une construction dure 15 s, plus l'attente de ceux qui gênent
export class LienJeu {
  constructor(ctx) {
    this.ctx = ctx;
    this.attendues = new Map();   // n -> { ws, finir }
  }
  static est(ws) { return (ws.deserializeAttachment() || {}).sorte === "jeu"; }
  ouvrir(jeton) {
    for (const w of this.ctx.getWebSockets("jeu")) { this.fermee(w); w.serializeAttachment({ sorte: "jeu" }); try { w.close(4002, "remplacé"); } catch (e) {} }   // elle traîne encore un moment
    const [client, serveur] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(serveur, ["jeu"]);
    this.ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
    serveur.serializeAttachment({ sorte: "jeu", jeton, quand: Date.now() });
    return new Response(null, { status: 101, webSocket: client });
  }
  prise(jeton) {
    return jeton && this.ctx.getWebSockets("jeu").find((w) => {
      const a = w.deserializeAttachment() || {}, ping = this.ctx.getWebSocketAutoResponseTimestamp(w);
      return a.jeton === jeton && Date.now() - Math.max(a.quand, ping ? ping.getTime() : 0) < MUET;
    });
  }
  demander(ws, ordre) {
    const n = crypto.randomUUID();
    return new Promise((resolve) => {
      const finir = (r) => { clearTimeout(minuterie); this.attendues.delete(n); resolve(r); };
      const minuterie = setTimeout(() => finir({ ok: false, texte: "Le serveur n'a pas répondu à temps." }), DELAI_JEU);
      this.attendues.set(n, { ws, finir });
      try { ws.send(JSON.stringify({ ...ordre, n })); } catch (e) { finir({ ok: false, texte: "Le lien avec le serveur vient de se couper. Réessaie dans un instant." }); }
    });
  }
  message(ws, brut) {
    if (typeof brut !== "string") return;
    let m;
    try { m = JSON.parse(brut); } catch (e) { return; }
    const a = m && this.attendues.get(m.n);
    if (a && a.ws === ws) a.finir(m);
  }
  fermee(ws) { for (const a of [...this.attendues.values()]) if (a.ws === ws) a.finir({ ok: false, texte: "Le serveur s'est arrêté, ou son lien s'est coupé." }); }
}
