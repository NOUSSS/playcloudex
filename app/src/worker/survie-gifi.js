// Worker « survie-gifi » : le cerveau des serveurs Minecraft partagés.
//
// - Chaque serveur est un « salon » (« principal » = Survie Lagon, « test »…). Un
//   Durable Object par salon sait qui héberge (verrou avec bail), gère le passage
//   de main et la génération courante du monde. Une génération n'est publiée que
//   par celui qui tient le verrou.
// - R2 garde les fichiers par contenu (<salon>/objets/<sha256>, compressés en
//   gzip par l'appli), les manifestes du monde (<salon>/mondes/<génération>.json),
//   ceux de l'appli (appli/<version>.json, appli/actuelle.json) et le registre des
//   serveurs (registre/serveurs.json : nom, code d'accès, adresses, clé playit).
//
// - Les serveurs créés depuis l'appli (admin) ont une adresse <sous-domaine>.exemple.com :
//   le Worker en tient le DNS à jour d'après leurs tunnels playit (secret CF_DNS : jeton
//   Cloudflare limité à l'édition DNS de exemple.com). Quand le compte playit n'a plus
//   d'agent libre, l'admin peut faire passer l'adresse (l'agent) d'un serveur à un autre :
//   le premier garde son monde, mais n'est plus joignable que depuis le PC qui l'héberge.
//   Il peut aussi la retirer d'avance (/admin/liberer) : l'agent attend dans
//   registre.adressesLibres, et le prochain serveur qui a besoin d'une adresse le reprend.
//
// - L'admin peut supprimer un serveur (/admin/supprimer) : il quitte la liste de tout le monde
//   (son code répond « supprime », l'appli le retire alors de sa liste), mais rien n'est
//   effacé : son entrée passe dans registre.supprimes, ses mondes restent dans R2, et
//   /admin/restaurer le remet tel quel, avec le même code.
// - Sons of the Forest : le personnage d'un joueur qui rejoint la partie sans l'héberger reste
//   sur son PC. Son appli l'envoie (/personnages, hors des générations : pas besoin du verrou)
//   pour que l'onglet Joueurs le montre ; le Coordinateur garde le plus récent de chacun.
//
// - Relais (VPS) : l'aiguilleur répond à la place d'un serveur éteint. Il demande ce qu'il doit
//   dire (/relais/etat) et signale qui a essayé de se connecter (/relais/envie) : l'appli de
//   chacun l'affiche (« Machin veut jouer »). Routes sans clé : elles ne disent rien de plus
//   que le relais lui-même, que tout le monde peut joindre (nom du serveur, éteint ou non), et
//   une envie n'est gardée que pour un pseudo déjà vu en jeu sur ce serveur.
// - Site (https://cloudex.exemple.com/<id>) : la page publique d'un serveur lit /public/serveur et
//   /public/joueurs, sans clé, en lecture seule (voir « vue publique »).
//
// Accès : l'en-tête X-Code (code d'accès d'un serveur) n'ouvre que ce serveur, plus
// la lecture de l'appli. X-Admin ouvre tout. X-Cle (ancienne clé partagée, avant les
// codes) ouvre encore le salon de l'en-tête X-Salon, le temps que toutes les applis
// se mettent à jour : retirer le secret CLE du Worker la désactive.

const BAIL = 3 * 60 * 1000;        // sans signal de l'hébergeur pendant 3 min : verrou libéré
const RESERVE = 5 * 60 * 1000;     // après un passage de main, la place est gardée 5 min au repreneur
const DUREE_ENVIE = 15 * 60 * 1000; // « Machin veut jouer » reste affiché 15 min (ou jusqu'à ce que quelqu'un héberge)
const CONNUS_MAX = 200;            // pseudos vus en jeu gardés par serveur
const GARDER_DERNIERES = 30;       // générations du monde gardées quoi qu'il arrive
const GARDER_JOURS = 30;           // + la dernière génération de chacun de ces jours
const GARDER_APPLI = 5;            // versions de l'appli gardées
const REGISTRE = "registre/serveurs.json";
const RESERVES = ["appli", "registre"];   // préfixes R2 qui ne sont pas des serveurs
const ALPHABET = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";   // ni 0/O ni 1/I/L : rien à confondre
const DOMAINE = "exemple.com";
const ZONE_DNS = "00000000000000000000000000000001";   // zone Cloudflare de exemple.com
const SOUS_DOMAINES_GARDES = ["www", "mail", "smtp", "ftp", "api", "admin", "minecraft", "bedrock", "send", "relais"];
// playit gratuit : 2 agents, donc 2 serveurs avec adresse (registre.playitMax sinon). Les ports
// (4 TCP et 4 UDP, lus par /tunnels/list le 19/10/2026) ne bloquent pas avant : un serveur en
// prend un de chaque.
const PLAYIT_MAX = 2;
const SHA_VIDE = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";   // sha256 d'un fichier vide
const GZIP_VIDE = new Uint8Array([0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0x0b, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

function json(donnees, statut = 200) {
  return new Response(JSON.stringify(donnees), {
    status: statut,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" },
  });
}

function nomSalon(req) {
  const s = (req.headers.get("x-salon") || "principal").toLowerCase().replace(/[^a-z0-9-]/g, "");
  return s || "principal";
}

// Vérifie par lots que les objets existent dans R2 ; renvoie ceux qui manquent.
async function manquants(seau, prefixe, hashes) {
  const absents = [];
  for (let i = 0; i < hashes.length; i += 50) {
    const lot = hashes.slice(i, i + 50);
    const tetes = await Promise.all(lot.map((h) => seau.head(prefixe + h)));
    lot.forEach((h, k) => { if (!tetes[k]) absents.push(h); });
  }
  return absents;
}

function hashesDe(manifeste) {
  return new Set(Object.values((manifeste && manifeste.fichiers) || {}).map((f) => f.h));
}

// Un manifeste ne cite que des chemins relatifs qui restent dans le dossier (ni « .. », ni
// chemin absolu) et des sha256 valides : il est appliqué tel quel sur le PC de chacun.
function manifesteValide(fichiers) {
  return Object.entries(fichiers).every(([chemin, f]) =>
    chemin.length > 0 && chemin.length <= 400 && !/[:\\]/.test(chemin) &&
    chemin.split("/").every((s) => s && s !== "." && s !== "..") &&
    f && /^[0-9a-f]{64}$/.test(f.h));
}

// Vérifie qu'un objet envoyé, une fois décompressé, a bien le sha256 qui lui sert de nom.
async function contenuConforme(seau, cle, attendu) {
  const o = await seau.get(cle);
  if (!o) return false;
  try {
    const empreinte = new crypto.DigestStream("SHA-256");
    await o.body.pipeThrough(new DecompressionStream("gzip")).pipeTo(empreinte);
    const hex = [...new Uint8Array(await empreinte.digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
    return hex === attendu;
  } catch (e) {
    return false;
  }
}

async function lireJson(seau, cle) {
  const o = await seau.get(cle);
  return o ? o.json() : null;
}

async function listerTout(seau, prefixe, options = {}) {
  const tout = [];
  let curseur;
  do {
    const page = await seau.list({ prefix: prefixe, cursor: curseur, limit: 1000, ...options });
    tout.push(...page.objects);
    curseur = page.truncated ? page.cursor : undefined;
  } while (curseur);
  return tout;
}

// ------------------------------------------------------------------ registre des serveurs

// Relu au plus toutes les 30 s par instance du Worker (chaque requête de l'appli en a besoin).
let registreEnCache = null, registreLu = 0;

async function lireRegistre(env, frais) {
  if (frais || !registreEnCache || Date.now() - registreLu > 30000) {
    registreEnCache = (await lireJson(env.SEAU, REGISTRE)) || { serveurs: {} };
    registreLu = Date.now();
  }
  return registreEnCache;
}

async function ecrireRegistre(env, registre) {
  await env.SEAU.put(REGISTRE, JSON.stringify(registre));
  registreEnCache = registre;
  registreLu = Date.now();
}

// Les codes se tapent à la main : casse, espaces et tirets ne comptent pas.
function normaliserCode(code) {
  return String(code || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
}

function serveurDuCode(registre, code, supprimes) {
  const n = normaliserCode(code);
  if (n.length < 8) return null;
  for (const [id, s] of Object.entries(supprimes ? registre.supprimes || {} : registre.serveurs))
    if (s.code && normaliserCode(s.code) === n) return id;
  return null;
}

// Un code ne sert qu'une fois, même celui d'un serveur supprimé (il le retrouve s'il est restauré).
const codePris = (registre, code) => serveurDuCode(registre, code) || serveurDuCode(registre, code, true);

// 12 caractères tirés au hasard (environ 59 bits) : impossible à deviner en essayant.
function nouveauCode() {
  const lettres = [];
  while (lettres.length < 12) {
    for (const o of crypto.getRandomValues(new Uint8Array(16))) {
      if (o < 248 && lettres.length < 12) lettres.push(ALPHABET[o % ALPHABET.length]);
    }
  }
  return [0, 4, 8].map((i) => lettres.slice(i, i + 4).join("")).join("-");
}

// Ce que l'appli reçoit d'un serveur dont elle a le code (la clé playit sert à héberger).
// jeu : « minecraft » (le serveur Paper) ou « sotf » (une partie de Sons of the Forest).
// relais : l'emplacement du relais (VPS + rathole) du serveur, s'il en a un, à la place de playit.
function vueServeur(id, s, registre) {
  return { id, nom: s.nom, jeu: s.jeu || "minecraft", adresses: s.adresses || {}, playit: s.playit || null, relais: relaisDe(registre, s) };
}

// Relais : un VPS où tourne rathole (registre.relais = { hote, dns, port, cle, emplacements }).
// hote : son IP, dns : son nom (entrée A faite à la main), port : celui où les PC qui hébergent
// se branchent, cle : sa clé publique Noise. Chaque emplacement (« e1 »…) a son jeton et ses
// deux ports publics, Java (TCP) et Bedrock (UDP) : un serveur en prend un (s.relais = "e1"),
// et le jeton ne sert qu'à cet emplacement. Pas de limite comme avec playit gratuit.
function relaisDe(registre, s) {
  const r = registre && registre.relais;
  const e = s && s.relais && r && r.emplacements ? r.emplacements[s.relais] : null;
  return e ? { hote: r.hote, dns: r.dns, port: r.port, cle: r.cle, service: s.relais, jeton: e.jeton, java: e.java, bedrock: e.bedrock } : null;
}

// Emplacements du relais qu'aucun serveur n'a (supprimés compris), du plus petit numéro au plus grand.
function emplacementsLibres(registre) {
  const tous = { ...(registre.supprimes || {}), ...registre.serveurs };
  const pris = new Set(Object.values(tous).map((s) => s && s.relais).filter(Boolean));
  return Object.keys((registre.relais && registre.relais.emplacements) || {})
    .filter((e) => !pris.has(e)).sort((a, b) => Number(a.slice(1)) - Number(b.slice(1)));
}

const portValide = (p) => Number.isInteger(p) && p >= 1 && p <= 65535;

// Réglage du relais envoyé par l'admin (serveurs.ps1 -ConfigRelais) : null s'il ne tient pas.
function relaisValide(r) {
  if (!r || typeof r !== "object") return null;
  if (!/^\d{1,3}(\.\d{1,3}){3}$/.test(r.hote || "") || !/^[a-z0-9.-]+\.[a-z]{2,}$/.test(r.dns || "")) return null;
  if (!portValide(r.port) || !/^[A-Za-z0-9+/]{43}=$/.test(r.cle || "")) return null;
  const emplacements = {};
  for (const [nom, e] of Object.entries(r.emplacements || {})) {
    if (!/^e\d{1,3}$/.test(nom) || !e || !/^[0-9a-f]{32,64}$/.test(e.jeton || "") || !portValide(e.java) || !portValide(e.bedrock)) return null;
    emplacements[nom] = { jeton: e.jeton, java: e.java, bedrock: e.bedrock };
  }
  if (!Object.keys(emplacements).length) return null;
  return { hote: r.hote, dns: r.dns, port: r.port, cle: r.cle, emplacements };
}
const JEUX = ["minecraft", "sotf"];

// Un salon de l'appli ou du registre n'est jamais un serveur, et un nom de serveur reste simple.
function idValide(id) {
  return typeof id === "string" && /^[a-z0-9][a-z0-9-]{1,31}$/.test(id) && !RESERVES.includes(id);
}

// ------------------------------------------------------------------ DNS (exemple.com)

// Un serveur créé par l'appli a une seule adresse, <sous-domaine>.exemple.com : un SRV
// pour Java (vers le tunnel TCP, sans port à taper) et un CNAME pour Bedrock (vers le
// tunnel UDP, avec son port). Les entrées écrites ici portent la marque [appli:<id>] dans
// leur commentaire : on ne touche jamais à une entrée qui ne l'a pas.
const marque = (id) => "[appli:" + id + "]";

function sousDomaineValide(s) {
  return typeof s === "string" && /^[a-z0-9]([a-z0-9-]{0,30}[a-z0-9])?$/.test(s) && !SOUS_DOMAINES_GARDES.includes(s);
}

async function cloudflare(env, methode, chemin, corps) {
  const r = await fetch((env.API_CF || "https://api.cloudflare.com/client/v4") + "/zones/" + ZONE_DNS + chemin, {
    method: methode,
    headers: { authorization: "Bearer " + env.CF_DNS, "content-type": "application/json" },
    body: corps ? JSON.stringify(corps) : undefined,
  });
  const d = await r.json().catch(() => ({}));
  if (!d.success) throw new Error("Cloudflare " + r.status + " : " + JSON.stringify(d.errors || d).slice(0, 300));
  return d.result;
}

const entreesDns = (env, nom) => cloudflare(env, "GET", "/dns_records?per_page=100&name=" + encodeURIComponent(nom));

// Libre pour ce serveur : rien à ce nom (ni à son SRV), ou seulement des entrées à sa marque.
async function dnsLibre(env, id, nom) {
  for (const n of [nom, "_minecraft._tcp." + nom])
    for (const e of await entreesDns(env, n)) if (!(e.comment || "").includes(marque(id))) return false;
  return true;
}

// Retire les entrées DNS d'un serveur (seulement celles à sa marque) : son adresse ne mène plus nulle part.
async function effacerDns(env, id, nom) {
  for (const n of [nom, "_minecraft._tcp." + nom])
    for (const e of await entreesDns(env, n))
      if ((e.comment || "").includes(marque(id))) await cloudflare(env, "DELETE", "/dns_records/" + e.id);
}

// L'adresse d'un serveur (son agent playit) peut passer à un autre s'il en a une, si le Worker
// en tient le DNS (pas une adresse faite à la main, comme minecraft.exemple.com) et si personne
// ne l'héberge ni ne s'apprête à le reprendre. Renvoie null, ou le refus à transmettre à l'appli.
async function refusCession(env, registre, id) {
  const s = registre.serveurs[id];
  if (!s) return { erreur: "absent" };
  if (!s.playit) return { erreur: "sans-adresse" };
  if (!s.dns) return { erreur: "dns-manuel" };
  const qui = await quiHeberge(env, id);
  return qui ? { erreur: "heberge", pseudo: qui.pseudo } : null;
}

// Celui qui héberge le serveur ou s'apprête à le reprendre ({ pseudo… }), ou null.
async function quiHeberge(env, id) {
  const stub = env.COORD.get(env.COORD.idFromName(id));
  const v = await (await stub.fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": id } }))).json();
  return v.hebergeur || v.reserve || null;
}

// Adresses retirées par l'admin (/admin/liberer) : l'agent playit reste sur le compte, sa clé
// attend ici avec le serveur qui l'avait ({ playit, de, nom, depuis }), jusqu'à ce qu'un serveur
// la reprenne (adresseLibre de /admin/serveur).
const adressesLibres = (registre) => registre.adressesLibres || [];

// L'agent d'une adresse retirée existe-t-il encore chez playit (l'admin a pu le supprimer sur
// playit.gg) ? true, false (playit refuse sa clé), ou null (playit injoignable : on ne sait pas).
async function agentExiste(env, secret) {
  try {
    const r = await fetch((env.API_PLAYIT || "https://api.playit.gg") + "/agents/rundata", {
      method: "POST",
      headers: { authorization: "Agent-Key " + secret, "content-type": "application/json", "user-agent": "survie-gifi-worker/1" },
      body: "{}",
    });
    const d = await r.json();
    return d && d.status === "success" ? true : d && d.status ? false : null;
  } catch (e) {
    return null;
  }
}

// Tunnels du serveur, lus chez playit avec sa clé : on ne croit jamais une adresse
// envoyée par un joueur.
async function tunnelsPlayit(env, secret) {
  const r = await fetch((env.API_PLAYIT || "https://api.playit.gg") + "/agents/rundata", {
    method: "POST",
    headers: { authorization: "Agent-Key " + secret, "content-type": "application/json", "user-agent": "survie-gifi-worker/1" },
    body: "{}",
  });
  const d = await r.json().catch(() => ({}));
  if (d.status !== "success" || !d.data) throw new Error("playit : " + JSON.stringify(d).slice(0, 300));
  const vue = (type) => {
    const t = (d.data.tunnels || []).find((x) => x.tunnel_type === type);
    return t ? { hote: t.custom_domain || t.assigned_domain, port: t.port && t.port.from } : null;
  };
  return { java: vue("minecraft-java"), bedrock: vue("minecraft-bedrock") };
}

// Les domaines joinmc.link ont leur propre SRV : un SRV ne pouvant pas viser un autre SRV,
// on suit le leur jusqu'à l'hôte et au port réels.
async function cibleSrv(env, java) {
  if (!java.hote.endsWith(".joinmc.link")) return java;
  const r = await fetch((env.API_DOH || "https://cloudflare-dns.com/dns-query") + "?type=SRV&name=_minecraft._tcp." + java.hote,
    { headers: { accept: "application/dns-json" } });
  const d = await r.json().catch(() => ({}));
  const rep = (d.Answer || []).find((a) => a.type === 33);
  if (!rep) throw new Error("SRV de " + java.hote + " introuvable");
  const [, , port, cible] = rep.data.split(" ");
  return { hote: cible.replace(/\.$/, ""), port: parseInt(port) };
}

const memeHote = (a, b) => String(a || "").toLowerCase().replace(/\.$/, "") === String(b || "").toLowerCase().replace(/\.$/, "");

// Met le DNS d'un serveur d'accord avec ses tunnels playit, puis ses adresses dans le
// registre. N'écrit que ce qui a changé.
async function synchroDns(env, id) {
  const registre = await lireRegistre(env, true);
  const s = registre.serveurs[id];
  const relais = relaisDe(registre, s);
  if (!s || !s.dns || (!s.playit && !relais)) return { ok: false, erreur: "pas-de-dns" };
  if (!env.CF_DNS) return { ok: false, erreur: "jeton-dns" };
  // Avec un relais, les adresses sont fixes : son nom et les ports de l'emplacement.
  const t = relais ? { java: { hote: relais.dns, port: relais.java }, bedrock: { hote: relais.dns, port: relais.bedrock } }
    : await tunnelsPlayit(env, s.playit);
  if (!t.java && !t.bedrock) return { ok: false, erreur: "pas-de-tunnel" };

  const nom = s.dns;
  const commentaire = ("Serveur Minecraft " + s.nom).slice(0, 55) + " " + marque(id);   // 100 caractères au plus
  const voulues = [];
  if (t.java) {
    const c = await cibleSrv(env, t.java);
    voulues.push({ type: "SRV", name: "_minecraft._tcp." + nom, data: { priority: 0, weight: 5, port: c.port, target: c.hote },
      pareil: (e) => e.data && e.data.port === c.port && memeHote(e.data.target, c.hote) });
  }
  const cname = t.bedrock || t.java;
  voulues.push({ type: "CNAME", name: nom, content: cname.hote, proxied: false,
    pareil: (e) => memeHote(e.content, cname.hote) && !e.proxied });

  let ecrites = 0;
  for (const v of voulues) {
    const existantes = await entreesDns(env, v.name);
    if (existantes.some((e) => !(e.comment || "").includes(marque(id)))) return { ok: false, erreur: "dns-pris", nom: v.name };
    const e = existantes.find((x) => x.type === v.type);
    if (e && v.pareil(e)) continue;
    const { pareil, ...entree } = v;
    const corps = { ...entree, ttl: 1, comment: commentaire };
    if (e) await cloudflare(env, "PATCH", "/dns_records/" + e.id, corps);
    else await cloudflare(env, "POST", "/dns_records", corps);
    ecrites++;
  }

  // Mêmes formes que ce que l'appli lit chez playit (pour voir si le DNS a pris du retard).
  const adresses = { java: nom };
  if (relais) Object.assign(adresses, { relaisJava: relais.dns + ":" + relais.java, bedrock: nom, portBedrock: String(relais.bedrock) });
  else {
    if (t.java) adresses.playitJava = t.java.hote.endsWith(".joinmc.link") ? t.java.hote : t.java.hote + ":" + t.java.port;
    if (t.bedrock) Object.assign(adresses, { bedrock: nom, portBedrock: String(t.bedrock.port), playitBedrock: t.bedrock.hote });
  }
  // NetherNet : les joueurs Bedrock passent par l'adresse Warden notée par noterBedrock, pas par le tunnel.
  const vieilles = s.adresses || {};
  if (vieilles.nethernet) Object.assign(adresses, { bedrock: vieilles.bedrock, portBedrock: vieilles.portBedrock, nethernet: true });
  // Consoles : le compte Xbox noté par noterConsole, que ses amis voient dans l'onglet Amis.
  if (vieilles.console) adresses.console = vieilles.console;
  if (JSON.stringify(adresses) !== JSON.stringify(s.adresses || {})) {
    s.adresses = adresses;
    s.maj = Date.now();
    await ecrireRegistre(env, registre);
  }
  return { ok: true, ecrites, adresses };
}

// Un joueur qui héberge demande la synchro à chaque mise en ligne : une fois par minute au
// plus et par serveur, pour ne pas épuiser les appels à Cloudflare et playit.
const derniereSynchroDns = new Map();

// NetherNet (Bedrock 26.60) : Geyser s'inscrit chez Warden, et les joueurs Bedrock entrent par
// <nom>.wdn.gg, port 443. Seul le journal de Geyser donne ce nom : l'appli qui héberge l'envoie
// (champ « bedrock » de /dns). On n'accepte qu'une adresse Warden.
function adresseWarden(v) {
  const m = typeof v === "string" && v.trim().toLowerCase().match(/^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.wdn\.gg)(?::(\d{1,5}))?$/);
  if (!m) return null;
  const port = m[3] ? parseInt(m[3], 10) : 443;
  return port >= 1 && port <= 65535 ? { hote: m[1], port: String(port) } : null;
}

// Vrai si le registre a changé.
async function noterBedrock(env, id, adr) {
  const registre = await lireRegistre(env, true);
  const s = registre.serveurs[id];
  if (!s) return false;
  const a = s.adresses || {};
  if (a.nethernet && a.bedrock === adr.hote && String(a.portBedrock) === adr.port) return false;
  s.adresses = { ...a, bedrock: adr.hote, portBedrock: adr.port, nethernet: true };
  s.maj = Date.now();
  await ecrireRegistre(env, registre);
  return true;
}

// Consoles (PS5, Xbox, Switch) : l'extension MCXboxBroadcast publie le serveur sur le compte
// Xbox du serveur, que les joueurs ajoutent en ami. Seul le journal de l'hébergeur donne son
// pseudo (champ « console » de /dns). Pseudo Xbox : lettres, chiffres, espaces, suffixe « #123 ».
function pseudoXbox(v) {
  const t = typeof v === "string" ? v.trim() : "";
  return /^[A-Za-z0-9][A-Za-z0-9 ]{0,15}(#\d{1,4})?$/.test(t) ? t : null;
}

// Vrai si le registre a changé.
async function noterConsole(env, id, pseudo) {
  const registre = await lireRegistre(env, true);
  const s = registre.serveurs[id];
  if (!s) return false;
  const a = s.adresses || {};
  if (a.console === pseudo) return false;
  s.adresses = { ...a, console: pseudo };
  s.maj = Date.now();
  await ecrireRegistre(env, registre);
  return true;
}

// ------------------------------------------------------------------ relais (aiguilleur du VPS)

// Le serveur dont l'emplacement du relais a ce port Java public ({ id, s }), ou null.
function serveurDuPortRelais(registre, port) {
  const emplacements = (registre.relais && registre.relais.emplacements) || {};
  const nom = Object.keys(emplacements).find((e) => emplacements[e].java === port);
  const id = nom && Object.keys(registre.serveurs).find((i) => registre.serveurs[i].relais === nom);
  return id ? { id, s: registre.serveurs[id] } : null;
}

// Où en est un serveur qui ne répond pas, pour le message de l'aiguilleur. libre : personne
// n'héberge ; passage : la place attend le repreneur, ou l'hébergeur s'arrête pour lui ;
// preparation : l'hébergeur prépare le serveur (synchro, démarrage, plugins, réglages) ;
// arret : il l'arrête ; enligne : il dit l'héberger (le serveur redémarre ou le lien est coupé).
function etatRelais(v) {
  const h = v.hebergeur;
  if (!h) return v.reserve ? "passage" : "libre";
  if (h.passage && h.passage.candidat) return "passage";
  if (h.etat === "arret" || h.etat === "envoi") return "arret";
  if (h.etat === "enligne") return "enligne";
  return "preparation";
}

async function routesRelais(req, env, url) {
  let port, pseudo;
  if (url.pathname === "/relais/etat" && req.method === "GET") port = Number(url.searchParams.get("port"));
  else if (url.pathname === "/relais/envie" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    port = corps.port;
    pseudo = corps.pseudo;
    if (typeof pseudo !== "string" || !/^[A-Za-z0-9_]{1,16}$/.test(pseudo)) return json({ erreur: "pseudo" }, 400);
  } else return json({ erreur: "route" }, 404);
  if (!portValide(port)) return json({ erreur: "port" }, 400);
  const trouve = serveurDuPortRelais(await lireRegistre(env), port);
  if (!trouve) return json({ erreur: "absent" }, 404);
  const stub = env.COORD.get(env.COORD.idFromName(trouve.id));
  if (pseudo) {
    const r = await stub.fetch(new Request("https://coordinateur/relais/envie", {
      method: "POST", headers: { "x-salon": trouve.id, "content-type": "application/json" }, body: JSON.stringify({ pseudo }),
    }));
    return json(await r.json(), r.status);
  }
  const v = await (await stub.fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": trouve.id } }))).json();
  return json({ nom: trouve.s.nom, etat: etatRelais(v) });
}

// Pseudos vus en jeu sur un serveur (Java : lettres, chiffres, « _ ») : seuls ceux-là peuvent
// faire dire « Machin veut jouer ». Vrai si la liste a changé.
function noterConnus(s, noms) {
  const c = s.connus || (s.connus = {});
  let change = false;
  for (const n of noms) {
    const nom = String(n == null ? "" : n).trim();
    if (!/^[A-Za-z0-9_]{1,16}$/.test(nom) || c[nom.toLowerCase()] === nom) continue;
    c[nom.toLowerCase()] = nom;
    change = true;
  }
  const cles = Object.keys(c);
  for (const k of cles.slice(0, Math.max(0, cles.length - CONNUS_MAX))) delete c[k];
  return change;
}

async function routesAdmin(req, env, url) {
  const registre = await lireRegistre(env, true);
  if (url.pathname === "/admin/serveurs" && req.method === "GET") return json({ ...registre, playitMax: registre.playitMax || PLAYIT_MAX, relaisLibres: emplacementsLibres(registre).length });
  if (url.pathname === "/admin/serveur" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id)) return json({ erreur: "id" }, 400);
    // nouveau : création depuis l'appli, l'identifiant ne doit pas déjà servir. Celui d'un serveur
    // supprimé non plus : ses mondes sont encore là, le nouveau repartirait de sa dernière génération.
    if (corps.nouveau && (registre.serveurs[corps.id] || (registre.supprimes || {})[corps.id])) return json({ erreur: "existe" }, 409);
    if ((registre.supprimes || {})[corps.id] && !registre.serveurs[corps.id]) return json({ erreur: "supprime" }, 409);
    const avant = registre.serveurs[corps.id] || { cree: Date.now() };
    const s = { ...avant, maj: Date.now() };
    if (typeof corps.nom === "string" && corps.nom.trim()) s.nom = corps.nom.trim().slice(0, 40);
    if (!s.nom) return json({ erreur: "nom" }, 400);
    if (corps.jeu !== undefined) {
      if (!JEUX.includes(corps.jeu)) return json({ erreur: "jeu" }, 400);
      // Le jeu d'un serveur ne change pas : sa clé playit, ses adresses et son dossier ne
      // serviraient pas à l'autre jeu. On en crée un nouveau.
      if (registre.serveurs[corps.id] && (avant.jeu || "minecraft") !== corps.jeu)
        return json({ erreur: "jeu-change", jeu: avant.jeu || "minecraft" }, 409);
      if (corps.jeu === "minecraft") delete s.jeu;
      else s.jeu = corps.jeu;
    }
    if (corps.adresses && typeof corps.adresses === "object") s.adresses = corps.adresses;
    if (corps.playit !== undefined) {
      const cle = corps.playit ? String(corps.playit) : null;
      // Une clé remplacée (serveurs.ps1 -Playit ou -SansPlayit) n'est jamais perdue : son agent
      // existe peut-être encore chez playit.
      if (s.playit && s.playit !== cle)
        registre.adressesPerimees = (registre.adressesPerimees || []).concat({ playit: s.playit, de: corps.id, nom: s.nom, perimee: Date.now() });
      s.playit = cle;
    }
    // dns : sous-domaine de exemple.com que l'appli tient à jour (null : plus aucun).
    if (corps.dns === null) delete s.dns;
    else if (corps.dns !== undefined) {
      if (!sousDomaineValide(corps.dns)) return json({ erreur: "sous-domaine" }, 400);
      if (!env.CF_DNS) return json({ erreur: "jeton-dns" }, 409);
      const nom = corps.dns + "." + DOMAINE;
      const autre = Object.entries(registre.serveurs).find(([i, x]) => i !== corps.id && x.dns === nom);
      if (autre || !(await dnsLibre(env, corps.id, nom))) return json({ erreur: "dns-pris", nom }, 409);
      s.dns = nom;
    }
    // relais : emplacement du relais (« e1 »…) que prend le serveur, libre (aucun autre serveur
    // ne l'a, supprimés compris) ; « libre » : le premier libre (création et « Lui donner une
    // adresse » dans l'appli) ; null : aucun.
    if (corps.relais === null) delete s.relais;
    else if (corps.relais === "libre") {
      if (corps.playit !== undefined || corps.prendreAdresseDe !== undefined || corps.adresseLibre) return json({ erreur: "donneur" }, 400);
      if (!s.dns) return json({ erreur: "sous-domaine" }, 400);
      if (!env.CF_DNS) return json({ erreur: "jeton-dns" }, 409);
      if (s.playit || s.relais) return json({ erreur: "deja-adresse" }, 409);
      const libre = emplacementsLibres(registre)[0];
      if (!libre) return json({ erreur: "relais-plein" }, 409);
      s.relais = libre;
    }
    else if (corps.relais !== undefined) {
      const emplacements = (registre.relais && registre.relais.emplacements) || {};
      if (typeof corps.relais !== "string" || !Object.prototype.hasOwnProperty.call(emplacements, corps.relais)) return json({ erreur: "relais" }, 400);
      const tous = { ...(registre.supprimes || {}), ...registre.serveurs };
      const autre = Object.keys(tous).find((i) => i !== corps.id && tous[i].relais === corps.relais);
      if (autre) return json({ erreur: "relais-pris", par: autre }, 409);
      s.relais = corps.relais;
    }
    // prendreAdresseDe : l'adresse (agent playit) d'un autre serveur passe à celui-ci, quand
    // playit n'en permet pas plus. L'autre garde son monde et son sous-domaine, mais plus de DNS.
    const de = corps.prendreAdresseDe;
    if (de !== undefined) {
      if (!idValide(de) || de === corps.id || corps.playit !== undefined || corps.adresseLibre) return json({ erreur: "donneur" }, 400);
      if (!s.dns) return json({ erreur: "sous-domaine" }, 400);
      if (!env.CF_DNS) return json({ erreur: "jeton-dns" }, 409);
      // Son propre agent ne doit pas se perdre en route.
      if (s.playit || s.relais) return json({ erreur: "deja-adresse" }, 409);
      const refus = await refusCession(env, registre, de);
      if (refus) return json({ ...refus, donneur: de }, 409);
    }
    // adresseLibre : reprend une adresse retirée, la sienne d'abord (mêmes tunnels playit, donc
    // mêmes adresses qu'avant), sinon la plus ancienne. Pas de nouvel agent à valider sur playit.gg.
    let libre = null;
    if (corps.adresseLibre) {
      if (corps.playit !== undefined) return json({ erreur: "donneur" }, 400);
      if (!s.dns) return json({ erreur: "sous-domaine" }, 400);
      if (!env.CF_DNS) return json({ erreur: "jeton-dns" }, 409);
      if (s.playit || s.relais) return json({ erreur: "deja-adresse" }, 409);
      const liste = adressesLibres(registre);
      libre = liste.find((a) => a.de === corps.id) || liste[0];
      if (!libre) return json({ erreur: "pas-de-libre" }, 409);
      if ((await agentExiste(env, libre.playit)) === false) {
        // Agent supprimé chez playit : on ne le propose plus, sans rien effacer pour autant.
        registre.adressesLibres = liste.filter((a) => a !== libre);
        registre.adressesPerimees = (registre.adressesPerimees || []).concat({ ...libre, perimee: Date.now() });
        await ecrireRegistre(env, registre);
        return json({ erreur: "libre-perimee", nom: libre.nom }, 409);
      }
    }
    // essai : tout vérifier sans rien enregistrer (l'appli le fait avant de télécharger quoi que ce soit).
    if (corps.essai) return json({ ok: true, essai: true });
    if (!s.code || corps.nouveauCode) {
      do s.code = nouveauCode(); while (codePris(registre, s.code));
    }
    if (de !== undefined) {
      const d = registre.serveurs[de];
      try { await effacerDns(env, de, d.dns); }
      catch (e) { return json({ erreur: "synchro", detail: String(e && e.message || e) }, 409); }
      s.playit = d.playit;
      d.playit = null;
      d.adresses = {};
      d.maj = Date.now();
      derniereSynchroDns.delete(de);
    }
    if (libre) {
      registre.adressesLibres = adressesLibres(registre).filter((a) => a !== libre);
      s.playit = libre.playit;
    }
    derniereSynchroDns.delete(corps.id);
    registre.serveurs[corps.id] = s;
    await ecrireRegistre(env, registre);
    return json({ ok: true, id: corps.id, ...s });
  }
  // Retire l'adresse (l'agent playit) d'un serveur sans la donner à un autre, pour en faire de
  // la place : mêmes règles que prendreAdresseDe. Ses entrées DNS sont effacées, l'agent et ses
  // tunnels restent tels quels chez playit, sa clé attend dans registre.adressesLibres. Le
  // serveur garde son monde, son code et son sous-domaine (réservé).
  if (url.pathname === "/admin/liberer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id)) return json({ erreur: "id" }, 400);
    const refus = await refusCession(env, registre, corps.id);
    if (refus) return json({ ...refus, donneur: corps.id }, 409);
    if (!env.CF_DNS) return json({ erreur: "jeton-dns" }, 409);
    const s = registre.serveurs[corps.id];
    // La clé quitte le registre d'abord : un PC qui prend la place ensuite relit le serveur
    // (après /prendre) et n'a plus d'adresse. Puis on revérifie : celui qui a pris la place
    // entre-temps garde la sienne, et rien n'est retiré.
    const libre = { playit: s.playit, de: corps.id, nom: s.nom, depuis: Date.now() };
    const avant = s.adresses;
    // Relu avant d'y toucher : une autre requête admin a pu écrire entre-temps (une création qui
    // a repris cette clé…). Reprise ailleurs, elle y reste.
    const remettre = async () => {
      const r = await lireRegistre(env, true);
      const libres = adressesLibres(r);
      const i = libres.findIndex((a) => a.playit === libre.playit && a.de === libre.de && a.depuis === libre.depuis);
      const actuel = r.serveurs[corps.id];
      if (i < 0 || !actuel || actuel.playit) return;
      r.adressesLibres = libres.filter((_, j) => j !== i);
      actuel.playit = libre.playit;
      actuel.adresses = avant;
      actuel.maj = Date.now();
      await ecrireRegistre(env, r);
    };
    registre.adressesLibres = adressesLibres(registre).concat(libre);
    s.playit = null;
    s.adresses = {};
    s.maj = Date.now();
    await ecrireRegistre(env, registre);
    const qui = await quiHeberge(env, corps.id).catch(() => ({ pseudo: "?" }));   // dans le doute, on n'y touche pas
    if (qui) {
      await remettre();
      return json({ erreur: "heberge", pseudo: qui.pseudo, donneur: corps.id }, 409);
    }
    try { await effacerDns(env, corps.id, s.dns); }
    catch (e) {
      await remettre();
      return json({ erreur: "synchro", donneur: corps.id, detail: String(e && e.message || e) }, 409);
    }
    derniereSynchroDns.delete(corps.id);
    return json({ ok: true, id: corps.id, libres: registre.adressesLibres.length });
  }
  // Supprime un serveur pour tout le monde : il sort de registre.serveurs (son code ne marche
  // plus, l'appli de chacun le retire de sa liste) et attend dans registre.supprimes. Rien n'est
  // effacé : ses mondes restent dans R2, son identifiant reste pris, et son adresse playit (s'il
  // en a une) part dans adressesLibres comme avec /admin/liberer. Personne ne doit l'héberger ;
  // Survie Lagon (principal) ne se supprime pas.
  if (url.pathname === "/admin/supprimer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id) || !registre.serveurs[corps.id]) return json({ erreur: "absent" }, 404);
    if (corps.id === "principal") return json({ erreur: "principal" }, 409);
    const s = registre.serveurs[corps.id];
    if (s.playit && !s.dns) return json({ erreur: "dns-manuel" }, 409);
    // Un serveur sur le relais rend son emplacement (noté dans relaisAvant : /admin/restaurer le
    // lui redonne s'il est encore libre) et ses entrées DNS partent.
    const dnsRelais = !s.playit && !!s.relais && !!s.dns;
    if ((s.playit || dnsRelais) && !env.CF_DNS) return json({ erreur: "jeton-dns" }, 409);
    const avant = await quiHeberge(env, corps.id).catch(() => ({ pseudo: "?" }));   // dans le doute, on n'y touche pas
    if (avant) return json({ erreur: "heberge", pseudo: avant.pseudo }, 409);
    // Comme /admin/liberer : le code cesse de marcher d'abord, puis on revérifie. Celui qui a pris
    // la place entre-temps garde le serveur, qui revient tel quel dans la liste.
    const remettre = async () => {
      const r = await lireRegistre(env, true);
      const parti = (r.supprimes || {})[corps.id];
      if (!parti || r.serveurs[corps.id]) return;
      const { supprime, ...remis } = parti;
      r.serveurs[corps.id] = remis;
      delete r.supprimes[corps.id];
      await ecrireRegistre(env, r);
    };
    registre.supprimes = { ...(registre.supprimes || {}), [corps.id]: { ...s, supprime: Date.now() } };
    delete registre.serveurs[corps.id];
    derniereSynchroDns.delete(corps.id);
    await ecrireRegistre(env, registre);
    const qui = await quiHeberge(env, corps.id).catch(() => ({ pseudo: "?" }));
    if (qui) {
      await remettre();
      return json({ erreur: "heberge", pseudo: qui.pseudo }, 409);
    }
    if (dnsRelais) {
      try { await effacerDns(env, corps.id, s.dns); }
      catch (e) {
        await remettre();
        return json({ erreur: "synchro", detail: String(e && e.message || e) }, 409);
      }
    }
    if (s.playit) {
      try { await effacerDns(env, corps.id, s.dns); }
      catch (e) {
        await remettre();
        return json({ erreur: "synchro", detail: String(e && e.message || e) }, 409);
      }
      const r = await lireRegistre(env, true);
      const parti = (r.supprimes || {})[corps.id];
      if (parti && parti.playit) {
        r.adressesLibres = adressesLibres(r).concat({ playit: parti.playit, de: corps.id, nom: parti.nom, depuis: Date.now() });
        parti.playit = null;
        parti.adresses = {};
        await ecrireRegistre(env, r);
      }
    }
    if (s.relais) {
      const r = await lireRegistre(env, true);
      const parti = (r.supprimes || {})[corps.id];
      if (parti && parti.relais) {
        parti.relaisAvant = parti.relais;
        delete parti.relais;
        parti.adresses = {};
        await ecrireRegistre(env, r);
      }
    }
    return json({ ok: true, id: corps.id });
  }
  // Remet un serveur supprimé dans la liste, avec son code et ses mondes. Il reprend son
  // emplacement du relais s'il est encore libre ; sinon, ou avec playit, il revient sans adresse
  // (« Lui donner une adresse » lui en redonne une).
  if (url.pathname === "/admin/restaurer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    const supprimes = registre.supprimes || {};
    if (!idValide(corps.id) || !supprimes[corps.id] || registre.serveurs[corps.id]) return json({ erreur: "absent" }, 404);
    const { supprime, relaisAvant, ...s } = supprimes[corps.id];
    if (relaisAvant && !s.relais && !s.playit && emplacementsLibres(registre).includes(relaisAvant)) s.relais = relaisAvant;
    registre.serveurs[corps.id] = { ...s, maj: Date.now() };
    delete supprimes[corps.id];
    await ecrireRegistre(env, registre);
    return json({ ok: true, id: corps.id, ...registre.serveurs[corps.id] });
  }
  // Réglages de tous les serveurs : playitMax, nombre d'adresses que permet le compte playit
  // (2 en gratuit, plus avec Premium).
  if (url.pathname === "/admin/reglages" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (corps.playitMax !== undefined) {
      const n = Number(corps.playitMax);
      if (!Number.isInteger(n) || n < 1 || n > 100) return json({ erreur: "playitMax" }, 400);
      registre.playitMax = n;
      await ecrireRegistre(env, registre);
    }
    // relais : le VPS et ses emplacements (voir relaisDe). Un emplacement pris ne disparaît pas.
    if (corps.relais !== undefined) {
      const r = relaisValide(corps.relais);
      if (!r) return json({ erreur: "relais" }, 400);
      const tous = { ...(registre.supprimes || {}), ...registre.serveurs };
      const perdu = Object.keys(tous).find((i) => tous[i].relais && !r.emplacements[tous[i].relais]);
      if (perdu) return json({ erreur: "relais-pris", par: perdu }, 409);
      registre.relais = r;
      await ecrireRegistre(env, registre);
    }
    return json({ ok: true, playitMax: registre.playitMax || PLAYIT_MAX, relais: Object.keys((registre.relais || {}).emplacements || {}).length });
  }
  if (url.pathname === "/admin/dns" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id) || !registre.serveurs[corps.id]) return json({ erreur: "id" }, 400);
    try { return json(await synchroDns(env, corps.id)); }
    catch (e) { return json({ ok: false, erreur: "synchro", detail: String(e && e.message || e) }); }
  }
  // Serveur dont le monde courant manque dans R2 (effacé à la main) : voir « /admin/reparer »
  // dans le Coordinateur. Le Worker ne transmet jamais /admin/… venu d'un joueur.
  if (url.pathname === "/admin/reparer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id) || !registre.serveurs[corps.id]) return json({ erreur: "id" }, 400);
    const stub = env.COORD.get(env.COORD.idFromName(corps.id));
    return stub.fetch(new Request("https://coordinateur/admin/reparer", { method: "POST", headers: { "x-salon": corps.id } }));
  }
  return json({ erreur: "route" }, 404);
}

// ------------------------------------------------------------------ vue publique (site)
//
// La page d'un serveur sur le site (https://cloudex.exemple.com/<id>, Worker « cloudex-site », par
// sa liaison de service) : routes sans clé, en lecture seule, comme /relais/etat. Elles ne disent
// que ce que voit déjà quiconque rejoint le serveur ou lit son DNS : nom, adresses, qui héberge,
// qui joue, les statistiques et le stuff des joueurs tirés du monde (coffre de l'Ender exclu). Jamais le code d'accès, la clé
// playit, le jeton du relais ni l'identifiant des PC. Un serveur supprimé, ou marqué
// « prive: true » dans le registre, n'y est pas.

const JOUEURS_PUBLICS_MAX = 60;

function serveurPublic(registre, id) {
  const s = /^[a-z0-9-]{1,40}$/.test(id || "") ? registre.serveurs[id] : null;
  return s && !s.prive ? s : null;
}

const texteCourt = (v, n) => (typeof v === "string" ? v.slice(0, n) : null);
const nombreOuNull = (v) => (Number.isFinite(v) ? v : null);

async function vuePublique(env, id, s) {
  const stub = env.COORD.get(env.COORD.idFromName(id));
  const appel = (chemin) => stub.fetch(new Request("https://coordinateur" + chemin, { headers: { "x-salon": id } })).then((r) => r.json());
  const [v, m] = await Promise.all([appel("/etat"), appel("/mondes").catch(() => ({ generations: [] }))]);
  const a = s.adresses || {};
  const adresses = {};
  for (const k of ["java", "bedrock", "portBedrock", "console"]) if (typeof a[k] === "string" && a[k]) adresses[k] = a[k].slice(0, 120);
  if (a.nethernet) adresses.nethernet = true;
  const h = v.hebergeur;
  const c = h && h.passage && h.passage.candidat;
  return {
    id, nom: s.nom, jeu: s.jeu || "minecraft", adresses,
    maintenant: v.maintenant, generation: v.generation, majMonde: v.majMonde, parQui: texteCourt(v.parQui, 40),
    majPersonnages: v.majPersonnages || 0,
    hebergeur: h ? {
      pseudo: texteCourt(h.pseudo, 40), depuis: nombreOuNull(h.depuis), etat: texteCourt(h.etat, 20),
      joueurs: Array.isArray(h.joueurs) ? h.joueurs.slice(0, 100).map((j) => texteCourt(j, 40)) : [],
      passage: h.passage ? { depuis: nombreOuNull(h.passage.depuis), candidat: c ? texteCourt(c.pseudo, 40) : null } : null,
    } : null,
    reserve: v.reserve ? { pseudo: texteCourt(v.reserve.pseudo, 40), jusqua: nombreOuNull(v.reserve.jusqua) } : null,
    envies: (v.envies || []).slice(0, 20).map((e) => ({ pseudo: texteCourt(e.pseudo, 16), quand: nombreOuNull(e.quand) })),
    generations: ((m && m.generations) || []).slice(0, 80).map((g) => ({ generation: g.generation, date: g.date, par: texteCourt(g.par, 40) })),
  };
}

// Un fichier du monde (gzippé dans R2 sous son sha256), en octets ; null s'il manque.
async function octetsDuMonde(env, id, h) {
  if (!/^[0-9a-f]{64}$/.test(h || "")) return null;
  const o = await env.SEAU.get(id + "/objets/" + h);
  if (!o) return null;
  try { return new Uint8Array(await new Response(o.body.pipeThrough(new DecompressionStream("gzip"))).arrayBuffer()); }
  catch (e) { return null; }
}
async function jsonDuMonde(env, id, h) {
  const b = await octetsDuMonde(env, id, h);
  try { return b ? JSON.parse(new TextDecoder().decode(b)) : null; } catch (e) { return null; }
}

// Lecteur NBT minimal (level.dat, déjà décompressé) : un objet { nom: valeur }, listes en tableaux,
// longs en Number (assez précis pour l'heure du monde).
// octetsGardes : les tableaux d'octets (couleurs d'une carte) sont rendus au lieu d'être sautés.
// Les petits tableaux d'entiers (positions [x, y, z], UUID) sont rendus en tableau.
function lireNbt(octets, octetsGardes) {
  const d = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  let i = 0;
  const chaine = () => { const n = d.getUint16(i); i += 2; const t = new TextDecoder().decode(octets.subarray(i, i + n)); i += n; return t; };
  const valeur = (type) => {
    switch (type) {
      case 1: return d.getInt8(i++);
      case 2: i += 2; return d.getInt16(i - 2);
      case 3: i += 4; return d.getInt32(i - 4);
      case 4: i += 8; return Number(d.getBigInt64(i - 8));
      case 5: i += 4; return d.getFloat32(i - 4);
      case 6: i += 8; return d.getFloat64(i - 8);
      case 7: { const n = d.getInt32(i); i += 4 + n; return octetsGardes ? octets.subarray(i - n, i) : null; }
      case 8: return chaine();
      case 9: { const t = d.getInt8(i++); const n = d.getInt32(i); i += 4; const l = []; for (let k = 0; k < n; k++) l.push(valeur(t)); return l; }
      case 10: { const o = {}; for (;;) { const t = d.getInt8(i++); if (t === 0) return o; const nom = chaine(); o[nom] = valeur(t); } }
      case 11: { const n = d.getInt32(i); i += 4; if (n > 16) { i += 4 * n; return null; } const l = []; for (let k = 0; k < n; k++) { l.push(d.getInt32(i)); i += 4; } return l; }
      case 12: { const n = d.getInt32(i); i += 4 + 8 * n; return null; }
      default: throw new Error("nbt");
    }
  };
  const t = d.getInt8(i++);
  chaine();
  return valeur(t);
}

async function gunzip(octets) {
  return new Uint8Array(await new Response(new Response(octets).body.pipeThrough(new DecompressionStream("gzip"))).arrayBuffer());
}

function statsJoueur(j) {
  const p = (j && j.stats && j.stats["minecraft:custom"]) || {};
  const n = (k) => (Number.isFinite(p["minecraft:" + k]) ? p["minecraft:" + k] : 0);
  const tues = (j && j.stats && j.stats["minecraft:killed"]) || {};
  const somme = (o) => Object.values(o || {}).reduce((t, x) => t + (Number.isFinite(x) ? x : 0), 0);
  const cm = ["walk_one_cm", "sprint_one_cm", "crouch_one_cm", "swim_one_cm", "walk_on_water_one_cm", "walk_under_water_one_cm",
    "climb_one_cm", "fly_one_cm", "aviate_one_cm", "horse_one_cm", "boat_one_cm", "minecart_one_cm", "pig_one_cm", "strider_one_cm",
    "happy_ghast_one_cm", "nautilus_one_cm"].reduce((t, k) => t + n(k), 0);
  return {
    secondes: Math.round((n("play_time") || n("play_one_minute")) / 20),   // en ticks (20 par seconde)
    morts: n("deaths"), creatures: n("mob_kills"), joueursTues: n("player_kills"),
    dragon: Number.isFinite(tues["minecraft:ender_dragon"]) ? tues["minecraft:ender_dragon"] : 0,
    blocsMines: somme(j && j.stats && j.stats["minecraft:mined"]),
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

// Monde Minecraft : jour et version (level.dat) ; joueurs qui ont des statistiques, nommés d'après
// usercache.json, où Paper met l'expiration un mois après la dernière connexion.
async function mondeMinecraft(env, id, fichiers) {
  const parMonde = {};
  for (const chemin of Object.keys(fichiers)) {
    const m = /^([^/]+)\/(?:players\/)?stats\/([0-9a-f-]{36})\.json$/i.exec(chemin);
    if (m) (parMonde[m[1]] = parMonde[m[1]] || []).push({ uuid: m[2].toLowerCase(), h: fichiers[chemin].h });
  }
  const nomMonde = Object.keys(parMonde).sort((x, y) => parMonde[y].length - parMonde[x].length || (y === "world") - (x === "world"))[0]
    || (fichiers["world/level.dat"] ? "world" : null);
  const resultat = { joueurs: [], monde: null };
  if (!nomMonde) return resultat;
  try {
    const niveau = fichiers[nomMonde + "/level.dat"] && await octetsDuMonde(env, id, fichiers[nomMonde + "/level.dat"].h);
    const data = niveau && (lireNbt(await gunzip(niveau)) || {}).Data;
    if (data) resultat.monde = {
      jour: Number.isFinite(data.DayTime) ? Math.floor(data.DayTime / 24000) + 1 : null,
      version: data.Version && typeof data.Version.Name === "string" ? data.Version.Name.slice(0, 20) : null,
    };
    // Depuis 26.x, l'heure du jour n'est plus dans level.dat : horloge de l'Overworld dans
    // world_clocks.dat de sa dimension (total_ticks).
    if (resultat.monde && resultat.monde.jour == null) {
      const horloge = fichiers[nomMonde + "/dimensions/minecraft/overworld/data/minecraft/world_clocks.dat"]
        || fichiers[nomMonde + "/data/minecraft/world_clocks.dat"];
      const o = horloge && await octetsDuMonde(env, id, horloge.h);
      const c = o && ((lireNbt(await gunzip(o)) || {}).data || {})["minecraft:overworld"];
      if (c && Number.isFinite(c.total_ticks) && c.total_ticks > 0) resultat.monde.jour = Math.floor(c.total_ticks / 24000) + 1;
    }
  } catch (e) {}
  const cache = fichiers["usercache.json"] ? await jsonDuMonde(env, id, fichiers["usercache.json"].h) : null;
  const noms = {};
  for (const e of Array.isArray(cache) ? cache : []) {
    if (e && typeof e.uuid === "string" && typeof e.name === "string") {
      const fin = dateUsercache(e.expiresOn);
      // Un mois du calendrier avant l'expiration (pas 30 jours : décembre en a 31).
      let derniere = null;
      if (fin) { const d = new Date(fin); d.setUTCMonth(d.getUTCMonth() - 1); derniere = Math.min(d.getTime(), Date.now()); }
      noms[e.uuid.toLowerCase()] = { nom: e.name.slice(0, 40), derniere };
    }
  }
  const liste = (parMonde[nomMonde] || [])
    .filter((j) => j.uuid !== "00000000-0000-0000-0000-000000000000" && noms[j.uuid])
    .sort((x, y) => (noms[y.uuid].derniere || 0) - (noms[x.uuid].derniere || 0))
    .slice(0, JOUEURS_PUBLICS_MAX);
  const stats = await Promise.all(liste.map((j) => jsonDuMonde(env, id, j.h)));
  resultat.joueurs = liste.map((j, i) => ({
    // Joueurs Bedrock (Floodgate) : uuid en 00000000-0000-0000-…, pseudo précédé d'un point.
    nom: noms[j.uuid].nom, uuid: j.uuid, bedrock: j.uuid.startsWith("00000000-0000-0000-"),
    derniere: noms[j.uuid].derniere, ...statsJoueur(stats[i]),
  }));
  return resultat;
}

// Partie de Sons of the Forest : ceux dont le personnage est dans le dossier du serveur (ils l'ont
// hébergée), ceux qui l'ont rejointe sans l'héberger (/personnages), l'hôte de la dernière sauvegarde.
async function partieSotf(env, id, fichiers) {
  const partie = fichiers["partie.json"] ? await jsonDuMonde(env, id, fichiers["partie.json"].h) : null;
  const stub = env.COORD.get(env.COORD.idFromName(id));
  const venus = await stub.fetch(new Request("https://coordinateur/personnages", { headers: { "x-salon": id } })).then((r) => r.json()).catch(() => ({}));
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
  for (const p of venus.personnages || []) ajouter(p.pseudo, p.date, false);
  if (partie && partie.hote) ajouter(partie.hote, Date.parse(partie.date), true);
  return {
    joueurs: Object.values(joueurs).sort((x, y) => (y.derniere || 0) - (x.derniere || 0)),
    partie: partie ? { nom: texteCourt(partie.nom, 80), hote: texteCourt(partie.hote, 40), date: Date.parse(partie.date) || null } : null,
  };
}

// Les joueurs, lus dans la génération courante : gardés en cache par génération (elle ne change
// plus une fois publiée).
async function joueursPublics(env, id, s) {
  const stub = env.COORD.get(env.COORD.idFromName(id));
  const v = await stub.fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": id } })).then((r) => r.json());
  const jeu = s.jeu || "minecraft";
  const cle = "https://cache.survie-gifi/public/joueurs/v2/" + id + "/" + v.generation + "-" + (v.majPersonnages || 0);
  const cache = typeof caches !== "undefined" ? caches.default : null;
  if (cache) {
    const deja = await cache.match(cle);
    if (deja) return deja.json();
  }
  let resultat = { generation: v.generation, jeu, joueurs: [] };
  const m = v.generation ? await lireJson(env.SEAU, id + "/mondes/" + v.generation + ".json") : null;
  if (m) Object.assign(resultat, jeu === "sotf" ? await partieSotf(env, id, m.fichiers || {}) : await mondeMinecraft(env, id, m.fichiers || {}));
  if (cache) await cache.put(cle, new Response(JSON.stringify(resultat), { headers: { "cache-control": "max-age=604800" } }));
  return resultat;
}

// Texte d'un composant de texte Minecraft (chaîne, JSON ou compound NBT), sans mise en forme.
function texteMc(v, profondeur = 0) {
  if (v == null || profondeur > 4) return "";
  if (typeof v === "string") {
    if (/^[{["]/.test(v)) { try { return texteMc(JSON.parse(v), profondeur + 1); } catch (e) {} }
    return v;
  }
  if (Array.isArray(v)) return v.map((x) => texteMc(x, profondeur + 1)).join("");
  if (typeof v === "object") return (typeof v.text === "string" ? v.text : "") + (Array.isArray(v.extra) ? v.extra.map((x) => texteMc(x, profondeur + 1)).join("") : "");
  return "";
}

const court = (id) => String(id || "").replace(/^minecraft:/, "").slice(0, 60);

// Une pile d'objets (format 1.20.5+ « components », ou ancien « tag ») → ce que montre la page.
function objetPublic(p) {
  if (!p || typeof p.id !== "string" || /(^|:)air$/.test(p.id)) return null;
  const c = p.components || {};
  const o = { id: court(p.id), n: Number.isFinite(p.count) ? p.count : Number.isFinite(p.Count) ? p.Count : 1 };
  const nom = c["minecraft:custom_name"] != null ? texteMc(c["minecraft:custom_name"]) : p.tag && p.tag.display ? texteMc(p.tag.display.Name) : "";
  if (nom) o.nom = nom.slice(0, 60);
  const ench = [];
  for (const cle of ["minecraft:enchantments", "minecraft:stored_enchantments"]) {
    const e = c[cle];
    const niveaux = e && typeof e === "object" ? (e.levels && typeof e.levels === "object" ? e.levels : e) : null;
    if (niveaux) for (const [k, n] of Object.entries(niveaux)) if (Number.isFinite(n) && k !== "show_in_tooltip") ench.push([court(k), n]);
  }
  for (const e of (p.tag && (p.tag.Enchantments || p.tag.StoredEnchantments)) || []) if (e && e.id) ench.push([court(e.id), e.lvl | 0]);
  if (ench.length) o.ench = ench.slice(0, 20);
  const degats = Number.isFinite(c["minecraft:damage"]) ? c["minecraft:damage"] : p.tag && Number.isFinite(p.tag.Damage) ? p.tag.Damage : 0;
  if (degats > 0) o.degats = degats;
  if (Number.isFinite(c["minecraft:max_damage"])) o.max = c["minecraft:max_damage"];
  return o;
}

// L'icône du serveur (server-icon.png de la génération courante, 64 × 64 dans le jeu) : rien
// d'autre du dossier n'est servi. 404 sans icône ; la page dessine alors un bloc d'herbe.
async function iconePublique(env, id, s) {
  const absent = () => new Response("absent", { status: 404, headers: { "Cache-Control": "public, max-age=300" } });
  if ((s.jeu || "minecraft") !== "minecraft") return absent();
  const stub = env.COORD.get(env.COORD.idFromName(id));
  const v = await stub.fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": id } })).then((r) => r.json());
  if (!v.generation) return absent();
  const m = await lireJson(env.SEAU, id + "/mondes/" + v.generation + ".json");
  const f = m && m.fichiers && m.fichiers["server-icon.png"];
  const png = f && await octetsDuMonde(env, id, f.h);
  const signature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
  if (!png || png.length > 256 * 1024 || signature.some((o, i) => png[i] !== o)) return absent();
  return new Response(png, { headers: { "Content-Type": "image/png", "Cache-Control": "public, max-age=300", "X-Content-Type-Options": "nosniff" } });
}

// ------------------------------------------------------------------ progrès, carte, repères

// Le dossier du monde (« world » d'ordinaire) : celui qui a level.dat.
function dossierMonde(fichiers) {
  if (fichiers["world/level.dat"]) return "world";
  const c = Object.keys(fichiers).find((x) => /^[^/]+\/level\.dat$/.test(x));
  return c ? c.split("/")[0] : null;
}

async function etatCoord(env, id) {
  const stub = env.COORD.get(env.COORD.idFromName(id));
  return stub.fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": id } })).then((r) => r.json());
}

// Gardé dans le cache par génération : le monde d'une génération ne change plus.
async function parGeneration(nom, id, generation, calcul) {
  const cle = "https://cache.survie-gifi/public/" + nom + "/v1/" + id + "/" + generation;
  const cache = typeof caches !== "undefined" ? caches.default : null;
  if (cache) { const deja = await cache.match(cle); if (deja) return deja.json(); }
  const r = await calcul();
  if (cache) await cache.put(cle, new Response(JSON.stringify(r), { headers: { "cache-control": "max-age=604800" } }));
  return r;
}

// Progrès (advancements/<uuid>.json) : pour chaque joueur, les progrès faits et quand (dernier
// critère rempli). Les recettes débloquées n'en sont pas.
async function progresPublics(env, id, s, masques) {
  const v = await etatCoord(env, id);
  if ((s.jeu || "minecraft") !== "minecraft" || !v.generation) return { joueurs: [] };
  const r = await parGeneration("progres", id, v.generation, async () => {
    const m = await lireJson(env.SEAU, id + "/mondes/" + v.generation + ".json");
    const fichiers = (m && m.fichiers) || {};
    const joueurs = [];
    for (const [chemin, f] of Object.entries(fichiers)) {
      const x = /^[^/]+\/(?:players\/)?advancements\/([0-9a-f-]{36})\.json$/i.exec(chemin);
      if (!x || joueurs.length >= 200) continue;
      const a = await jsonDuMonde(env, id, f.h);
      if (!a || typeof a !== "object") continue;
      const faits = [];
      for (const [cle, p] of Object.entries(a)) {
        if (!p || p.done !== true || !/^minecraft:[a-z_]+\/[a-z0-9_/]+$/.test(cle) || cle.startsWith("minecraft:recipes/")) continue;
        const dates = Object.values(p.criteria || {}).map(dateUsercache).filter(Number.isFinite);
        faits.push([cle.slice(10), dates.length ? Math.max(...dates) : null]);
      }
      if (faits.length) joueurs.push({ uuid: x[1].toLowerCase(), faits: faits.slice(0, 300) });
    }
    return { generation: v.generation, joueurs };
  });
  return { ...r, joueurs: r.joueurs.filter((j) => !masques.has(j.uuid)) };
}

// Fichier de région (.mca) : 1024 morceaux au plus, chacun compressé à part (zlib d'ordinaire).
async function morceauxRegion(octets) {
  const d = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  const sortie = [];
  for (let k = 0; k < 1024 && 4 * k + 4 <= octets.length; k++) {
    const loc = d.getUint32(4 * k), debut = (loc >>> 8) * 4096;
    if (!debut || debut + 5 > octets.length) continue;
    const longueur = d.getUint32(debut), sorte = octets[debut + 4];
    const brut = octets.subarray(debut + 5, debut + 4 + longueur);
    try {
      if (sorte === 2) sortie.push(new Uint8Array(await new Response(new Response(brut).body.pipeThrough(new DecompressionStream("deflate"))).arrayBuffer()));
      else if (sorte === 1) sortie.push(await gunzip(brut));
      else if (sorte === 3) sortie.push(brut);
    } catch (e) {}
  }
  return sortie;
}

// Points proches réunis en un seul (un portail fait plusieurs blocs, un village a parfois deux cloches).
function regrouper(points, rayon) {
  const groupes = [];
  for (const p of points) {
    const g = groupes.find((q) => Math.abs(q.x - p[0]) <= rayon && Math.abs(q.z - p[2]) <= rayon);
    if (g) { g.n++; g.sx += p[0]; g.sy += p[1]; g.sz += p[2]; g.x = g.sx / g.n; g.z = g.sz / g.n; }
    else groupes.push({ n: 1, sx: p[0], sy: p[1], sz: p[2], x: p[0], z: p[2] });
  }
  return groupes.map((g) => [Math.round(g.sx / g.n), Math.round(g.sy / g.n), Math.round(g.sz / g.n)]);
}

const DIMS = { overworld: "overworld", the_nether: "the_nether", the_end: "the_end" };
const dimCourte = (x) => { const c = String(x || "").replace(/^minecraft:/, ""); return DIMS[c] || (x === 0 ? "overworld" : x === -1 ? "the_nether" : x === 1 ? "the_end" : null); };

// La carte : cartes faites en jeu (map_N.dat, 128 × 128 couleurs), régions explorées, point
// d'apparition, dernière position et lit de chaque joueur, villages (cloches) et portails du Nether
// (fichiers poi). Rien d'autre du monde n'est lu.
async function cartePublique(env, id, s, masques) {
  const v = await etatCoord(env, id);
  if ((s.jeu || "minecraft") !== "minecraft" || !v.generation) return null;
  const r = await parGeneration("carte", id, v.generation, async () => {
    const m = await lireJson(env.SEAU, id + "/mondes/" + v.generation + ".json");
    const fichiers = (m && m.fichiers) || {};
    const monde = dossierMonde(fichiers);
    const resultat = { generation: v.generation, cartes: [], regions: {}, spawn: null, joueurs: [], villages: [], portails: {} };
    if (!monde) return resultat;
    const lire = async (chemin, garder) => { const o = fichiers[chemin] && await octetsDuMonde(env, id, fichiers[chemin].h); return o ? lireNbt(await gunzip(o), garder) : null; };
    try {
      const data = ((await lire(monde + "/level.dat")) || {}).Data || {};
      const sp = data.spawn && Array.isArray(data.spawn.pos) ? data.spawn.pos : Number.isFinite(data.SpawnX) ? [data.SpawnX, data.SpawnY, data.SpawnZ] : null;
      if (sp) resultat.spawn = [sp[0], sp[1], sp[2]];
    } catch (e) {}
    const b64 = (u8) => { let t = ""; for (let k = 0; k < u8.length; k += 0x8000) t += String.fromCharCode.apply(null, u8.subarray(k, k + 0x8000)); return btoa(t); };
    for (const chemin of Object.keys(fichiers)) {
      // Cartes : data/minecraft/maps/<n>.dat depuis 26.x, data/map_<n>.dat avant.
      let x = /^[^/]+\/data\/(?:minecraft\/)?maps\/(?:map_)?(\d+)\.dat$/.exec(chemin) || /^[^/]+\/data\/map_(\d+)\.dat$/.exec(chemin);
      if (x && resultat.cartes.length < 400) {
        try {
          const c = ((await lire(chemin, true)) || {}).data;
          const dim = c && dimCourte(c.dimension);
          if (c && dim && c.colors && c.colors.length === 16384 && c.colors.some((o) => o !== 0))
            resultat.cartes.push({ n: Number(x[1]), dim, x: c.xCenter | 0, z: c.zCenter | 0, echelle: Math.max(0, Math.min(4, c.scale | 0)), couleurs: b64(c.colors) });
        } catch (e) {}
        continue;
      }
      x = /^[^/]+\/(?:dimensions\/minecraft\/([a-z_]+)\/|(DIM-1\/|DIM1\/)?)region\/r\.(-?\d+)\.(-?\d+)\.mca$/.exec(chemin);
      if (x) {
        const dim = x[1] ? DIMS[x[1]] : x[2] === "DIM-1/" ? "the_nether" : x[2] === "DIM1/" ? "the_end" : "overworld";
        if (dim && (fichiers[chemin].t || 1) > 8192) (resultat.regions[dim] = resultat.regions[dim] || []).push([Number(x[3]), Number(x[4])]);
      }
    }
    // Joueurs : dernière position et lit (respawn depuis 1.21.5, SpawnX… avant).
    for (const [chemin, f] of Object.entries(fichiers)) {
      const x = /^[^/]+\/(?:players\/data|playerdata)\/([0-9a-f-]{36})\.dat$/i.exec(chemin);
      if (!x || resultat.joueurs.length >= 200) continue;
      try {
        const n = lireNbt(await gunzip(await octetsDuMonde(env, id, f.h))) || {};
        const j = { uuid: x[1].toLowerCase() };
        if (Array.isArray(n.Pos) && n.Pos.length === 3) { j.pos = n.Pos.map((c) => Math.floor(c)); j.dim = dimCourte(n.Dimension) || "overworld"; }
        const lit = n.respawn && Array.isArray(n.respawn.pos) ? { pos: n.respawn.pos, dim: n.respawn.dimension }
          : Number.isFinite(n.SpawnX) ? { pos: [n.SpawnX, n.SpawnY, n.SpawnZ], dim: n.SpawnDimension } : null;
        if (lit) j.lit = { pos: lit.pos.slice(0, 3), dim: dimCourte(lit.dim) || "overworld" };
        if (j.pos || j.lit) resultat.joueurs.push(j);
      } catch (e) {}
    }
    // Villages (cloches, « meeting ») et portails du Nether, dans les fichiers poi.
    const cloches = [], portails = { overworld: [], the_nether: [] };
    for (const [chemin, f] of Object.entries(fichiers)) {
      const x = /^[^/]+\/(?:dimensions\/minecraft\/([a-z_]+)\/|(DIM-1\/)?)poi\/r\.-?\d+\.-?\d+\.mca$/.exec(chemin);
      if (!x) continue;
      const dim = x[1] ? DIMS[x[1]] : x[2] ? "the_nether" : "overworld";
      if (dim !== "overworld" && dim !== "the_nether") continue;
      const o = await octetsDuMonde(env, id, f.h);
      if (!o) continue;
      for (const morceau of await morceauxRegion(o)) {
        let n;
        try { n = lireNbt(morceau) || {}; } catch (e) { continue; }
        for (const section of Object.values(n.Sections || {})) {
          for (const r of (section && section.Records) || []) {
            if (!r || !Array.isArray(r.pos)) continue;
            if (r.type === "minecraft:meeting" && dim === "overworld") cloches.push(r.pos);
            else if (r.type === "minecraft:nether_portal") portails[dim].push(r.pos);
          }
        }
      }
    }
    resultat.villages = regrouper(cloches, 48).slice(0, 200);
    for (const d of Object.keys(portails)) resultat.portails[d] = regrouper(portails[d], 6).slice(0, 200);
    return resultat;
  });
  return { ...r, joueurs: r.joueurs.filter((j) => !masques.has(j.uuid)), reperes: await lireReperes(env, id) };
}

// Repères notés à la main (maison, hub du Nether…) : <id>/reperes.json, lus par tous, changés
// par ceux qui ont le code du serveur (route /reperes).
const TYPES_REPERE = ["maison", "base", "portail", "hub", "ferme", "mine", "village", "autre"];
async function lireReperes(env, id) {
  const r = await lireJson(env.SEAU, id + "/reperes.json").catch(() => null);
  return Array.isArray(r && r.reperes) ? r.reperes : [];
}
function repereValide(r) {
  if (!r || typeof r !== "object") return null;
  const nom = texteCourt(r.nom, 40);
  const coord = (v) => (Number.isFinite(Number(v)) && Math.abs(Number(v)) <= 30000000 ? Math.round(Number(v)) : null);
  const x = coord(r.x), y = r.y === "" || r.y == null ? null : coord(r.y), z = coord(r.z);
  const dim = DIMS[r.dim] || null;
  if (!nom || x == null || z == null || !dim) return null;
  return { nom, type: TYPES_REPERE.includes(r.type) ? r.type : "autre", dim, x, y, z, note: texteCourt(r.note || "", 120) || undefined };
}
async function routeReperes(req, env, salon, registre) {
  const s = registre.serveurs[salon];
  if (!s || (s.jeu || "minecraft") !== "minecraft") return json({ erreur: "absent" }, 404);
  if (req.method === "GET") return json({ id: salon, reperes: await lireReperes(env, salon) });
  if (req.method !== "POST") return json({ erreur: "methode" }, 405);
  const corps = await req.json().catch(() => ({}));
  // La page dit de quel serveur elle parle : un code d'un autre serveur ne change rien ici.
  if (corps.id !== salon) return json({ ok: false, erreur: "code" }, 403);
  if (corps.action === "verifier") return json({ ok: true, id: salon });
  const reperes = await lireReperes(env, salon);
  const qui = texteCourt(corps.par, 40);
  if (corps.action === "ajouter" || corps.action === "modifier") {
    const r = repereValide(corps.repere);
    if (!r) return json({ ok: false, erreur: "repere" }, 400);
    if (corps.action === "ajouter") {
      if (reperes.length >= 200) return json({ ok: false, erreur: "trop" }, 400);
      reperes.push({ id: crypto.randomUUID().slice(0, 8), ...r, par: qui || undefined, quand: Date.now() });
    } else {
      const i = reperes.findIndex((x) => x.id === corps.repere.id);
      if (i < 0) return json({ ok: false, erreur: "absent" }, 404);
      reperes[i] = { ...reperes[i], ...r, par: qui || reperes[i].par, quand: Date.now() };
    }
  } else if (corps.action === "supprimer") {
    const i = reperes.findIndex((x) => x.id === (corps.repere && corps.repere.id));
    if (i < 0) return json({ ok: false, erreur: "absent" }, 404);
    reperes.splice(i, 1);
  } else return json({ ok: false, erreur: "action" }, 400);
  await env.SEAU.put(salon + "/reperes.json", JSON.stringify({ reperes }), { httpMetadata: { contentType: "application/json" } });
  return json({ ok: true, reperes });
}

// La fiche d'un joueur Minecraft (playerdata/<uuid>.dat de la génération courante) : inventaire,
// armure, seconde main, vie, faim, niveau, position. Le coffre de l'Ender reste privé, comme
// dans l'appli : « EnderItems » n'est jamais renvoyé.
async function fichePublique(env, id, s, uuid) {
  const stub = env.COORD.get(env.COORD.idFromName(id));
  const v = await stub.fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": id } })).then((r) => r.json());
  if ((s.jeu || "minecraft") !== "minecraft" || !v.generation) return null;
  const cle = "https://cache.survie-gifi/public/joueur/" + id + "/" + v.generation + "/" + uuid;
  const cache = typeof caches !== "undefined" ? caches.default : null;
  if (cache) {
    const deja = await cache.match(cle);
    if (deja) return deja.json();
  }
  const m = await lireJson(env.SEAU, id + "/mondes/" + v.generation + ".json");
  const fichiers = (m && m.fichiers) || {};
  const chemin = Object.keys(fichiers).find((c) => new RegExp("^[^/]+/(?:players/data|playerdata)/" + uuid + "\\.dat$", "i").test(c));
  if (!chemin) return null;
  const brut = await octetsDuMonde(env, id, fichiers[chemin].h);
  if (!brut) return null;
  const n = lireNbt(await gunzip(brut)) || {};
  const inventaire = [], equipement = {};
  for (const p of Array.isArray(n.Inventory) ? n.Inventory : []) {
    const o = objetPublic(p), slot = p && Number.isFinite(p.Slot) ? p.Slot : -1;
    if (!o) continue;
    const ancien = { 100: "feet", 101: "legs", 102: "chest", 103: "head", [-106]: "offhand" }[slot];
    if (ancien) equipement[ancien] = o;
    else if (slot >= 0 && slot < 36) inventaire.push({ slot, ...o });
  }
  for (const [k, p] of Object.entries(n.equipment && typeof n.equipment === "object" ? n.equipment : {})) {
    const o = objetPublic(p);
    if (o && ["head", "chest", "legs", "feet", "offhand"].includes(k)) equipement[k] = o;
  }
  let vieMax = 20;
  for (const a of Array.isArray(n.attributes) ? n.attributes : []) if (/max_health$/.test(a.id || a.Name || "")) vieMax = Number.isFinite(a.base) ? a.base : Number.isFinite(a.Base) ? a.Base : 20;
  const pos = Array.isArray(n.Pos) ? n.Pos.map((x) => Math.floor(x)) : null;
  const fiche = {
    uuid, generation: v.generation,
    vie: Number.isFinite(n.Health) ? Math.round(n.Health * 10) / 10 : 20, vieMax,
    faim: Number.isFinite(n.foodLevel) ? n.foodLevel : 20,
    niveau: Number.isFinite(n.XpLevel) ? n.XpLevel : 0, xp: Number.isFinite(n.XpP) ? n.XpP : 0,
    mode: Number.isFinite(n.playerGameType) ? n.playerGameType : 0,
    selection: Number.isFinite(n.SelectedItemSlot) ? n.SelectedItemSlot : 0,
    dimension: court(n.Dimension) || "overworld", pos,
    inventaire, equipement,
  };
  if (cache) await cache.put(cle, new Response(JSON.stringify(fiche), { headers: { "cache-control": "max-age=604800" } }));
  return fiche;
}

// Le serveur dont c'est l'adresse (<sous-domaine>.exemple.com, ou l'adresse Java faite à la main de
// Survie Lagon) : la page du serveur y est aussi servie, par Caddy sur le VPS du relais, qui demande
// ici s'il peut faire un certificat pour ce nom (on_demand_tls) puis passe la page au site.
function serveurDuDomaine(registre, domaine) {
  const d = String(domaine || "").toLowerCase().replace(/\.$/, "");
  if (!d.endsWith("." + DOMAINE) || d.length > 120) return null;
  const id = Object.keys(registre.serveurs).find((i) => {
    const s = registre.serveurs[i];
    return s && !s.prive && (String(s.dns || "").toLowerCase() === d || String((s.adresses || {}).java || "").toLowerCase() === d);
  });
  return id || null;
}

async function routesPubliques(req, env, url) {
  if (req.method !== "GET") return json({ erreur: "methode" }, 405);
  if (url.pathname === "/public/domaine") {
    const id = serveurDuDomaine(await lireRegistre(env), url.searchParams.get("domain"));
    return id ? json({ id }) : json({ erreur: "absent" }, 404);
  }
  const id = url.searchParams.get("id");
  const s = serveurPublic(await lireRegistre(env), id);
  if (!s) return json({ erreur: "absent" }, 404);
  if (url.pathname === "/public/serveur") return json(await vuePublique(env, id, s));
  if (url.pathname === "/public/icone") return iconePublique(env, id, s);
  // joueursMasques (registre, par serveur) : UUID cachés de la vue publique (comptes en double de
  // l'admin…). Leurs fichiers restent dans le monde.
  const masques = new Set((Array.isArray(s.joueursMasques) ? s.joueursMasques : []).map((u) => String(u).toLowerCase()));
  if (url.pathname === "/public/progres") return json(await progresPublics(env, id, s, masques));
  if (url.pathname === "/public/carte") {
    const c = await cartePublique(env, id, s, masques);
    return c ? json(c) : json({ erreur: "absent" }, 404);
  }
  if (url.pathname === "/public/joueurs") {
    const r = await joueursPublics(env, id, s);
    return json(masques.size && Array.isArray(r.joueurs) ? { ...r, joueurs: r.joueurs.filter((j) => !masques.has(String(j.uuid || "").toLowerCase())) } : r);
  }
  if (url.pathname === "/public/joueur") {
    const uuid = (url.searchParams.get("uuid") || "").toLowerCase();
    if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(uuid)) return json({ erreur: "uuid" }, 400);
    if (masques.has(uuid)) return json({ erreur: "absent" }, 404);
    const fiche = await fichePublique(env, id, s, uuid);
    return fiche ? json(fiche) : json({ erreur: "absent" }, 404);
  }
  return json({ erreur: "route" }, 404);
}

// ------------------------------------------------------------------ requêtes

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    // Sans clé (voir en tête) : jamais transmis tel quel au Coordinateur.
    if (url.pathname.startsWith("/relais/")) return routesRelais(req, env, url);
    if (url.pathname.startsWith("/public/")) return routesPubliques(req, env, url);
    const admin = !!env.ADMIN && req.headers.get("x-admin") === env.ADMIN;
    const ancienneCle = !!env.CLE && req.headers.get("x-cle") === env.CLE;
    const code = req.headers.get("x-code");
    const demande = nomSalon(req);

    // Qui parle, et à quel salon il a droit.
    let salon, registre = await lireRegistre(env);
    if (code) {
      let id = serveurDuCode(registre, code);
      // Code tout juste créé ou changé par l'admin : le cache de cette instance est peut-être ancien.
      // Un code déjà connu comme supprimé n'oblige pas à relire (les anciennes applis le sondent sans fin).
      if (!id && !serveurDuCode(registre, code, true)) id = serveurDuCode((registre = await lireRegistre(env, true)), code);
      const parti = id ? null : serveurDuCode(registre, code, true);
      // Serveur supprimé par l'admin : l'appli le retire de sa liste (les anciennes y voient un code
      // refusé). Il garde la lecture de l'appli, pour que les anciennes se mettent quand même à jour.
      if (parti && demande !== "appli") return json({ erreur: "supprime", id: parti, nom: registre.supprimes[parti].nom }, 401);
      if (!id && !parti) return json({ erreur: "code" }, 401);
      salon = demande === "appli" ? "appli" : id;
    } else if (admin || ancienneCle) {
      salon = demande;
    } else {
      return json({ erreur: "cle" }, 401);
    }
    if (salon === "registre") return json({ erreur: "salon" }, 400);

    if (url.pathname.startsWith("/admin/")) return admin ? routesAdmin(req, env, url) : json({ erreur: "admin" }, 403);

    // Le serveur de ce code : nom, adresses, clé du tunnel playit.
    if (url.pathname === "/serveur") {
      const s = registre.serveurs[salon];
      return s ? json(vueServeur(salon, s, registre)) : json({ erreur: "absent" }, 404);
    }

    // Une appli d'avant les codes d'accès récupère le code de son salon pour s'en servir ensuite.
    if (url.pathname === "/migration") {
      if (!ancienneCle) return json({ erreur: "cle" }, 401);
      const s = registre.serveurs[salon];
      return s ? json({ ok: true, ...vueServeur(salon, s, registre), code: s.code }) : json({ erreur: "absent" }, 404);
    }

    // Repères de la carte (page publique du serveur) : lus et changés avec le code du serveur.
    if (url.pathname === "/reperes") return salon === "appli" ? json({ erreur: "salon" }, 400) : routeReperes(req, env, salon, registre);

    // L'appli qui héberge a ses tunnels playit : le DNS du serveur suit (adresses lues chez playit).
    if (url.pathname === "/dns" && req.method === "POST") {
      const corps = await req.json().catch(() => ({}));
      let bedrockNote = false;
      if (corps && corps.bedrock !== undefined) {
        const adr = adresseWarden(corps.bedrock);
        if (!adr) return json({ ok: false, erreur: "bedrock" }, 400);
        bedrockNote = await noterBedrock(env, salon, adr);
      }
      let consoleNote = false;
      if (corps && corps.console !== undefined) {
        const pseudo = pseudoXbox(corps.console);
        if (!pseudo) return json({ ok: false, erreur: "console" }, 400);
        consoleNote = await noterConsole(env, salon, pseudo);
      }
      const avant = derniereSynchroDns.get(salon);
      if (avant && Date.now() - avant.quand < 60000) return json({ ...avant.resultat, bedrockNote, consoleNote });
      let resultat;
      try { resultat = await synchroDns(env, salon); }
      catch (e) { resultat = { ok: false, erreur: "synchro", detail: String(e && e.message || e) }; }
      derniereSynchroDns.set(salon, { quand: Date.now(), resultat });
      return json({ ...resultat, bedrockNote, consoleNote });
    }

    // Fichiers par contenu : directement entre l'appli et R2.
    const m = url.pathname.match(/^\/objet\/([0-9a-f]{64})$/);
    if (m) {
      const cle = salon + "/objets/" + m[1];
      if (req.method === "GET") {
        const o = await env.SEAU.get(cle);
        if (!o) return json({ erreur: "absent" }, 404);
        return new Response(o.body, { headers: { "content-length": String(o.size), "content-type": "application/gzip" } });
      }
      if (req.method === "PUT") {
        if (salon === "appli" && !admin) return json({ erreur: "admin" }, 403);
        const sha = (req.headers.get("x-sha256-gz") || "").toLowerCase();
        if (!/^[0-9a-f]{64}$/.test(sha)) return json({ erreur: "x-sha256-gz" }, 400);
        // Rangé par son contenu, un objet ne change plus : toutes les générations gardées le partagent.
        if (await env.SEAU.head(cle)) {
          if (req.body) await req.body.pipeTo(new WritableStream());
          return json({ ok: true, deja: true });
        }
        // Fichier vide : les applis d'avant le 19/10/2026 envoient 0 octet au lieu d'un gzip (défaut
        // de GZipStream). Son contenu est connu d'avance : on range le gzip vide, quoi qu'il arrive.
        if (m[1] === SHA_VIDE) {
          if (req.body) await req.body.pipeTo(new WritableStream());
          await env.SEAU.put(cle, GZIP_VIDE);
          return json({ ok: true });
        }
        // R2 refuse l'objet si les octets reçus ne correspondent pas au sha256 annoncé.
        try {
          await env.SEAU.put(cle, req.body, { sha256: sha });
        } catch (e) {
          return json({ erreur: "integrite", detail: String(e && e.message || e) }, 422);
        }
        if (!(await contenuConforme(env.SEAU, cle, m[1]))) {
          await env.SEAU.delete(cle);
          return json({ erreur: "contenu" }, 422);
        }
        return json({ ok: true });
      }
      return json({ erreur: "methode" }, 405);
    }

    if (url.pathname === "/appli") {
      if (req.method === "GET") return json((await lireJson(env.SEAU, "appli/actuelle.json")) || { version: 0, fichiers: {} });
      if (req.method === "POST") {
        if (!admin) return json({ erreur: "admin" }, 403);
        const corps = await req.json();
        const fichiers = corps.fichiers || {};
        if (!manifesteValide(fichiers)) return json({ ok: false, erreur: "chemins" }, 400);
        const absents = await manquants(env.SEAU, "appli/objets/", [...hashesDe({ fichiers })]);
        if (absents.length) return json({ ok: false, manquants: absents }, 409);
        const actuelle = await lireJson(env.SEAU, "appli/actuelle.json");
        const version = ((actuelle && actuelle.version) || 0) + 1;
        const manifeste = { version, date: Date.now(), fichiers };
        const texte = JSON.stringify(manifeste);
        await env.SEAU.put("appli/versions/" + version + ".json", texte);
        await env.SEAU.put("appli/actuelle.json", texte);
        return json({ ok: true, version });
      }
      return json({ erreur: "methode" }, 405);
    }

    // Le Durable Object lit le salon dans X-Salon : on y met celui qu'on vient d'autoriser.
    const entetes = new Headers(req.headers);
    entetes.set("x-salon", salon);
    const stub = env.COORD.get(env.COORD.idFromName(salon));
    return stub.fetch(new Request(req, { headers: entetes }));
  },

  // Ménage quotidien : vieilles générations et objets plus référencés.
  async scheduled(evenement, env, ctx) {
    ctx.waitUntil(menage(env));
  },
};

async function menage(env) {
  const seau = env.SEAU;
  const racines = await seau.list({ delimiter: "/" });
  const maintenant = Date.now();
  for (const prefixe of racines.delimitedPrefixes || []) {
    const salon = prefixe.replace(/\/$/, "");
    if (salon === "registre") continue;
    let gardes = [];
    if (salon === "appli") {
      const versions = (await listerTout(seau, "appli/versions/"))
        .map((o) => ({ cle: o.key, n: parseInt(o.key.split("/").pop()) }))
        .filter((v) => v.n > 0).sort((a, b) => b.n - a.n);
      gardes = versions.slice(0, GARDER_APPLI);
      for (const v of versions.slice(GARDER_APPLI)) await seau.delete(v.cle);
      gardes = gardes.map((v) => v.cle).concat("appli/actuelle.json");
    } else {
      const gens = (await listerTout(seau, salon + "/mondes/"))
        .map((o) => ({ cle: o.key, n: parseInt(o.key.split("/").pop()), date: o.uploaded.getTime() }))
        .filter((g) => g.n > 0).sort((a, b) => b.n - a.n);
      const garder = new Set(gens.slice(0, GARDER_DERNIERES).map((g) => g.n));
      const jours = new Set();
      for (const g of gens) {
        if (maintenant - g.date > GARDER_JOURS * 86400000) continue;
        const jour = new Date(g.date).toISOString().slice(0, 10);
        if (!jours.has(jour)) { jours.add(jour); garder.add(g.n); }
      }
      for (const g of gens) if (!garder.has(g.n)) await seau.delete(g.cle);
      gardes = gens.filter((g) => garder.has(g.n)).map((g) => g.cle);
    }

    const references = new Set();
    for (const cle of gardes) for (const h of hashesDe(await lireJson(seau, cle))) references.add(h);
    // Les personnages de ceux qui ont rejoint une partie de Sons of the Forest (gardés par le
    // Coordinateur, hors des générations). Illisibles : on n'efface rien de ce serveur.
    if (salon !== "appli") {
      try {
        const stub = env.COORD.get(env.COORD.idFromName(salon));
        const r = await stub.fetch(new Request("https://coordinateur/personnages", { headers: { "x-salon": salon } }));
        if (!r.ok) continue;
        for (const p of (await r.json()).personnages || []) references.add(p.h);
      } catch (e) {
        continue;
      }
    }
    const aSupprimer = (await listerTout(seau, salon + "/objets/"))
      .filter((o) => !references.has(o.key.split("/").pop()) && maintenant - o.uploaded.getTime() > 86400000)
      .map((o) => o.key);
    for (let i = 0; i < aSupprimer.length; i += 1000) await seau.delete(aSupprimer.slice(i, i + 1000));
  }
}

export class Coordinateur {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
    this.s = null;
  }

  async charger() {
    if (!this.s) {
      this.s = (await this.ctx.storage.get("etat")) ||
        { verrou: null, reserve: null, generation: 0, majMonde: 0, parQui: null };
    }
    const t = Date.now();
    if (this.s.verrou && t - this.s.verrou.signal > BAIL) this.s.verrou = null;
    if (this.s.reserve && t > this.s.reserve.jusqua) this.s.reserve = null;
    for (const [k, e] of Object.entries(this.s.envies || {})) if (t - e.quand > DUREE_ENVIE) delete this.s.envies[k];
    return this.s;
  }

  sauver() {
    return this.ctx.storage.put("etat", this.s);
  }

  vue(s) {
    const v = s.verrou;
    return {
      maintenant: Date.now(),
      generation: s.generation,
      majMonde: s.majMonde,
      parQui: s.parQui,
      hebergeur: v ? {
        machine: v.machine, pseudo: v.pseudo, depuis: v.depuis, signal: v.signal,
        etat: v.etat, joueurs: v.joueurs,
        passage: v.passage ? { depuis: v.passage.depuis, candidat: v.passage.candidat } : null,
      } : null,
      reserve: s.reserve,
      majPersonnages: s.majPersonnages || 0,
      // Ceux qui ont essayé de se connecter au serveur éteint (par le relais), le plus récent d'abord.
      envies: Object.values(s.envies || {}).sort((a, b) => b.quand - a.quand),
    };
  }

  async fetch(req) {
    const url = new URL(req.url);
    const salon = nomSalon(req);
    const s = await this.charger();
    const t = Date.now();
    const corps = req.method === "POST" ? await req.json().catch(() => ({})) : {};
    const tient = () => s.verrou && corps.jeton && s.verrou.jeton === corps.jeton;
    const perdu = () => json({ ok: false, perdu: true, ...this.vue(s) }, 409);
    const texte = (v, n) => String(v == null ? "" : v).slice(0, n);

    switch (url.pathname) {
      case "/etat":
        return json(this.vue(s));

      case "/prendre": {
        const machine = texte(corps.machine, 64);
        if (!machine) return json({ erreur: "machine" }, 400);
        // Reprendre son propre verrou (après un plantage) demande le jeton qu'on avait :
        // l'identifiant de machine est visible de tous dans /etat.
        if (s.verrou && (s.verrou.machine !== machine || s.verrou.jeton !== corps.ancien))
          return json({ ok: false, occupe: true, ...this.vue(s) }, 409);
        if (s.reserve && s.reserve.machine !== machine) return json({ ok: false, reserve: true, ...this.vue(s) }, 409);
        s.verrou = {
          machine, pseudo: texte(corps.pseudo, 40) || "?", jeton: crypto.randomUUID(),
          depuis: t, signal: t, etat: "synchro", joueurs: [], passage: null,
        };
        s.reserve = null;
        s.envies = {};   // quelqu'un héberge : ceux qui attendaient vont pouvoir jouer
        noterConnus(s, [s.verrou.pseudo]);
        await this.sauver();
        return json({ ok: true, jeton: s.verrou.jeton, ...this.vue(s) });
      }

      case "/signal": {
        if (!tient()) return perdu();
        s.verrou.signal = t;
        if (typeof corps.etat === "string") s.verrou.etat = texte(corps.etat, 20);
        if (Array.isArray(corps.joueurs)) {
          s.verrou.joueurs = corps.joueurs.slice(0, 100).map((j) => texte(j, 40));
          noterConnus(s, s.verrou.joueurs);
        }
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/passer": {
        if (!tient()) return perdu();
        s.verrou.passage = corps.actif ? { depuis: t, candidat: null } : null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/candidater": {
        const machine = texte(corps.machine, 64);
        if (!s.verrou || !s.verrou.passage) return json({ ok: false, raison: "pas-de-passage", ...this.vue(s) }, 409);
        if (s.verrou.machine === machine) return json({ ok: false, raison: "hebergeur", ...this.vue(s) }, 409);
        const c = s.verrou.passage.candidat;
        if (c && c.machine !== machine) return json({ ok: false, raison: "deja-pris", ...this.vue(s) }, 409);
        // precharge : le repreneur récupère le monde pendant que le serveur tourne encore ; pret :
        // la génération qu'il a déjà. L'hébergeur attend qu'il ait la sienne avant d'arrêter.
        // Le même repreneur rappelle /candidater pour dire où il en est (maj) : jamais pour se
        // réinscrire, il a pu renoncer entre-temps.
        if (corps.maj === true && !c) return json({ ok: false, raison: "pas-candidat", ...this.vue(s) }, 409);
        const pret = Number.isFinite(corps.pret) ? corps.pret : null;
        if (c) {
          if (typeof corps.precharge === "boolean") c.precharge = corps.precharge;
          if (pret !== null) c.pret = pret;
        } else {
          s.verrou.passage.candidat = { machine, pseudo: texte(corps.pseudo, 40) || "?", depuis: t, precharge: corps.precharge === true, pret: pret || 0 };
        }
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      // Par le relais (routesRelais) : quelqu'un a essayé de rejoindre le serveur éteint. Gardé
      // seulement pour un pseudo déjà vu en jeu ici, et quand personne n'héberge.
      case "/relais/envie": {
        const cle = texte(corps.pseudo, 16).toLowerCase();
        const nom = (s.connus || {})[cle];
        if (s.verrou || !nom) return json({ ok: true, garde: false, connu: !!nom });
        const envies = s.envies || (s.envies = {});
        if (envies[cle] && t - envies[cle].quand < 60000) return json({ ok: true, garde: false, connu: true });
        envies[cle] = { pseudo: nom, quand: t };
        await this.sauver();
        return json({ ok: true, garde: true, connu: true });
      }

      case "/renoncer": {
        const machine = texte(corps.machine, 64);
        const p = s.verrou && s.verrou.passage;
        if (p && p.candidat && p.candidat.machine === machine) p.candidat = null;
        if (s.reserve && s.reserve.machine === machine) s.reserve = null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/liberer": {
        if (!tient()) return perdu();
        const c = s.verrou.passage && s.verrou.passage.candidat;
        s.reserve = corps.passer && c ? { machine: c.machine, pseudo: c.pseudo, jusqua: t + RESERVE } : null;
        s.verrou = null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/monde": {
        if (req.method === "GET") {
          const gen = parseInt(url.searchParams.get("generation") || s.generation);
          if (!gen) return json({ generation: 0, fichiers: {} });
          const m = await lireJson(this.env.SEAU, salon + "/mondes/" + gen + ".json");
          return m ? json(m) : json({ erreur: "absent" }, 404);
        }
        return this.publier(s, salon, corps);
      }

      // Sons of the Forest : le personnage de ceux qui rejoignent la partie sans l'héberger, envoyé
      // par leur appli après chaque sauvegarde ({ pseudo, h : sha256 du zip déjà dans R2, date :
      // heure de la sauvegarde }). Un par joueur, le plus récent ; pas besoin du verrou.
      case "/personnages": {
        if (req.method === "GET") return json({ personnages: Object.values(s.personnages || {}), majPersonnages: s.majPersonnages || 0 });
        const pseudo = texte(corps.pseudo, 40).trim();
        const date = Number(corps.date);
        if (!pseudo || !/^[0-9a-f]{64}$/.test(corps.h || "") || !Number.isFinite(date) || date <= 0 || date > t + 86400000)
          return json({ ok: false, erreur: "personnage" }, 400);
        if (!(await this.env.SEAU.head(salon + "/objets/" + corps.h))) return json({ ok: false, manquants: [corps.h] }, 409);
        const cle = pseudo.toLowerCase();
        const liste = s.personnages || (s.personnages = {});
        const avant = liste[cle];
        if (avant && avant.date >= date) return json({ ok: true, garde: false });
        if (!avant && Object.keys(liste).length >= 50) return json({ ok: false, erreur: "trop" }, 409);
        liste[cle] = { pseudo, h: corps.h, date, recu: t };
        s.majPersonnages = t;
        await this.sauver();
        return json({ ok: true, garde: true, majPersonnages: t });
      }

      case "/mondes": {
        // « par » : qui l'a envoyée (métadonnée posée depuis le 11/12/2026, absente avant).
        const gens = (await listerTout(this.env.SEAU, salon + "/mondes/", { include: ["customMetadata"] }))
          .map((o) => ({ generation: parseInt(o.key.split("/").pop()), date: o.uploaded.getTime(), taille: o.size,
            par: (o.customMetadata && o.customMetadata.par) || null }))
          .filter((g) => g.generation > 0).sort((a, b) => b.generation - a.generation);
        return json({ generations: gens });
      }

      // Admin seulement (via routesAdmin). Revient à la dernière génération dont le manifeste
      // existe encore (0 s'il n'y en a plus) : rien n'est effacé ni écrasé, la prochaine
      // publication prend le numéro suivant, qui n'existe pas.
      case "/admin/reparer": {
        if (s.verrou) return json({ ok: false, occupe: true, ...this.vue(s) }, 409);
        if (!s.generation || await this.env.SEAU.head(salon + "/mondes/" + s.generation + ".json"))
          return json({ ok: true, inchange: true, ...this.vue(s) });
        const gens = (await listerTout(this.env.SEAU, salon + "/mondes/"))
          .map((o) => parseInt(o.key.split("/").pop())).filter((g) => g > 0 && g < s.generation);
        const gen = gens.length ? Math.max(...gens) : 0;
        const m = gen ? await lireJson(this.env.SEAU, salon + "/mondes/" + gen + ".json") : null;
        const avant = s.generation;
        s.generation = gen;
        s.majMonde = m ? m.date : 0;
        s.parQui = m ? m.par : null;
        s.parJeton = null;
        s.reserve = null;
        await this.sauver();
        return json({ ok: true, avant, ...this.vue(s) });
      }
    }
    return json({ erreur: "route" }, 404);
  }

  // Publie une nouvelle génération du monde. Seul le détenteur du verrou peut le
  // faire, et seulement à partir de la génération courante ; tous les fichiers
  // qu'elle cite doivent déjà être dans R2. Une base plus ancienne est acceptée si la
  // génération courante vient du même verrou : sa réponse s'était perdue, et le
  // manifeste envoyé (complet) est de toute façon plus récent.
  async publier(s, salon, corps) {
    let reponse;
    await this.ctx.blockConcurrencyWhile(async () => {
      if (!s.verrou || s.verrou.jeton !== corps.jeton) { reponse = json({ ok: false, perdu: true, ...this.vue(s) }, 409); return; }
      if (corps.base !== s.generation && s.parJeton !== corps.jeton) { reponse = json({ ok: false, conflit: true, ...this.vue(s) }, 409); return; }
      const fichiers = corps.fichiers || {};
      if (!manifesteValide(fichiers)) { reponse = json({ ok: false, erreur: "chemins" }, 400); return; }
      const avant = s.generation ? await lireJson(this.env.SEAU, salon + "/mondes/" + s.generation + ".json") : null;
      const connus = hashesDe(avant);
      const nouveaux = [...hashesDe({ fichiers })].filter((h) => !connus.has(h));
      const absents = await manquants(this.env.SEAU, salon + "/objets/", nouveaux);
      if (absents.length) { reponse = json({ ok: false, manquants: absents }, 409); return; }
      const t = Date.now();
      const gen = s.generation + 1;
      const manifeste = { generation: gen, base: s.generation, date: t, par: s.verrou.pseudo, fichiers };
      await this.env.SEAU.put(salon + "/mondes/" + gen + ".json", JSON.stringify(manifeste),
        { customMetadata: { par: String(s.verrou.pseudo || "").slice(0, 64) } });
      s.generation = gen;
      s.majMonde = t;
      s.parQui = s.verrou.pseudo;
      s.parJeton = s.verrou.jeton;
      s.verrou.signal = t;
      await this.sauver();
      reponse = json({ ok: true, ...this.vue(s) });
    });
    return reponse;
  }
}
