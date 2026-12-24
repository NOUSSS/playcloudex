// Banc de « piloter depuis le site » (worker/canal.js) : le vrai Worker en mémoire, de faux WebSockets.
// Usage : node --import wasm-loader.mjs banc-canal.mjs <cloudex-serveurs.js>
import { createHash } from "node:crypto";
if (!crypto.subtle.timingSafeEqual) crypto.subtle.timingSafeEqual = (a, b) => Buffer.compare(Buffer.from(a), Buffer.from(b)) === 0;
class Prise { constructor() { this.recus = []; this.ferme = null; }
  serializeAttachment(a) { this.a = structuredClone(a); } deserializeAttachment() { return this.a; }
  send(t) { if (this.ferme) throw new Error("fermée"); this.autre.recus.push(JSON.parse(t)); }
  close(code) { this.ferme = this.autre.ferme = code || 1000; } }
globalThis.WebSocketPair = class { constructor() { const a = new Prise(), b = new Prise(); a.autre = b; b.autre = a; this[0] = a; this[1] = b; } };
globalThis.WebSocketRequestResponsePair = class {};
// Node refuse un statut 101 : la réponse porte la prise à la place.
const Vraie = Response;
globalThis.Response = class extends Vraie { constructor(c, o = {}) { super(c, o.status === 101 ? { ...o, status: 200 } : o); if (o.webSocket) Object.defineProperty(this, "webSocket", { value: o.webSocket }); } };
const jeu = await import("file://" + process.argv[2]);

const CODES = { survie: "ABCD-EFGH-JKMN", autre: "PQRS-TUVW-XYZ2" };
let registre = { serveurs: { survie: { nom: "Survie", code: CODES.survie, adresses: { java: "survie.exemple.fr" } }, autre: { nom: "Autre", code: CODES.autre, adresses: { java: "autre.exemple.fr" } } } };
const SEAU = { async get(k) { return k === "registre/serveurs.json" && registre ? { async json() { return structuredClone(registre); }, async text() { return JSON.stringify(registre); } } : null; }, async head() { return null; }, async put() {}, async delete() {}, async list({ delimiter }) { return { objects: delimiter ? [] : [{ key: "survie/mondes/1.json" }], delimitedPrefixes: ["survie/"], truncated: false }; } };
const env = { SEAU, CLE_SITE: "cle", ADMIN: "admin", DOMAINE: "exemple.fr" }, objets = new Map();
env.COORD = { idFromName: (n) => n, get: (id) => {
  if (!objets.has(id)) { const st = new Map(), prises = [];
    const ctx = { storage: { get: async (k) => structuredClone(st.get(k)), put: async (k, v) => { st.set(k, structuredClone(v)); } }, blockConcurrencyWhile: (f) => f(), acceptWebSocket: (w, tags) => { w.tags = tags; w.objet = id; prises.push(w); },
      // Comme chez Cloudflare : une prise fermée ici reste listée tant que l'autre bout n'a pas répondu.
      getWebSockets: (t) => prises.filter((w) => !w.partie && (!t || w.tags.includes(t))), setWebSocketAutoResponse() {}, getWebSocketAutoResponseTimestamp: () => null };
    objets.set(id, new jeu.Coordinateur(ctx, env)); }
  return { fetch: (r) => objets.get(id).fetch(r) }; } };
const appel = (chemin, o = {}) => jeu.default.fetch(new Request("https://jeu" + chemin, { ...o, headers: { "content-type": "application/json", ...o.headers }, body: o.corps && JSON.stringify(o.corps) }), env, { waitUntil() {} });
const site = (chemin, o = {}) => appel(chemin, { ...o, headers: { "x-site-cle": "cle", "x-ip-visiteur": "203.0.113.5", ...o.headers } });
const dire = (client, m) => objets.get(client.autre.objet).webSocketMessage(client.autre, typeof m === "string" ? m : JSON.stringify(m));
const relier = async (mots, code) => { const r = await appel("/canal", { headers: { upgrade: "websocket", "x-code": code, "x-compte": createHash("sha256").update("cloudex-site:" + mots).digest("hex") } }); return r.webSocket || r.status; };
let ok = 0, ko = 0;
const verifie = (nom, cond, detail) => { cond ? ok++ : ko++; console.log((cond ? "OK    " : "ECHEC ") + nom + (cond ? "" : " : " + JSON.stringify(detail))); };
const SAIT = ["heberger", "arreter", "commande", "pseudo", "parefeu"], TOM = "loup lune sable vent", LINA = "chat rose nuit bois";
const bonjour = (pc, codes) => ({ t: "bonjour", pc, nom: "PC", pseudo: "Tom", version: "102", sait: SAIT, codes });
const entrer = async (corps) => { const r = await site("/site/compte/entrer", { method: "POST", corps }); return { statut: r.status, ...(await r.json()) }; };
const ouvrir = async (session) => (await site("/site/canal", { headers: { upgrade: "websocket", "x-session": session } })).webSocket;
let n = 0;
const ordre = async (page, pc, nom, id, plus) => { const num = "0000000" + ++n; page.recus.length = 0; await dire(page, { t: "ordre", n: num, pc, nom, id, ...plus }); return page.recus.find((m) => m.t === "reponse"); };

verifie("canal : un code inconnu est refusé", (await relier(TOM, "AAAA-AAAA-AAAA")) === 403 || (await relier(TOM, "AAAA-AAAA-AAAA")) === 401);
verifie("phrase sans aucun PC : refusée, et rien n'est créé", (await entrer({ phrase: TOM })).erreur === "inconnu");
const A = "a".repeat(32), B = "b".repeat(32);
const tom = await relier(TOM, CODES.survie); await dire(tom, bonjour(A, [CODES.survie, "FAUX-FAUX-FAUX"]));
const lina = await relier(LINA, CODES.autre); await dire(lina, bonjour(B, [CODES.autre]));
const e = await entrer({ phrase: "Loup, LUNE sâble vent" });
verifie("phrase avec majuscules et accents : connecté", e.ok && /^[0-9a-f]{64}\.[0-9a-f]{64}$/.test(e.session), e);
const page = await ouvrir(e.session);
verifie("la page ne voit que les PC de son compte, et leurs vrais serveurs", page.recus[0].pcs.length === 1 && page.recus[0].pcs[0].serveurs.join() === "survie" && !JSON.stringify(page.recus).includes("ABCD"), page.recus);
verifie("un ordre connu arrive au PC", !(await ordre(page, A, "arreter", "survie")) && tom.recus.at(-1).nom === "arreter", tom.recus.at(-1));
verifie("pseudo : sans serveur, mais au PC de ce compte seulement ; le pare-feu en exige un", !(await ordre(page, A, "pseudo", null, { texte: "Tom" })) && tom.recus.at(-1).nom === "pseudo"
  && (await ordre(page, B, "pseudo", null, { texte: "Tom" })).erreur === "pc" && (await ordre(page, A, "parefeu", null)).erreur === "serveur");
await dire(tom, { ...bonjour(A, [CODES.survie]), pseudo: null, pseudoPalworld: "Lea_du_31" });
verifie("pseudo pris pour Palworld : la page sait qu'il n'est pas de Minecraft", page.recus.at(-1).pcs[0].pseudoPalworld === "Lea_du_31" && !page.recus.at(-1).pcs[0].pseudo, page.recus.at(-1));
const avant = lina.recus.length + tom.recus.length;
verifie("ordre inventé, PC d'un autre compte, serveur que ce PC n'a pas, ordre que son Cloudex ne connaît pas : refusés",
  (await ordre(page, A, "supprimerTout", "survie")).erreur === "ordre" && (await ordre(page, A, "constructor", "survie")).erreur === "ordre" && (await ordre(page, B, "arreter", "autre")).erreur === "pc"
  && (await ordre(page, A, "arreter", "autre")).erreur === "serveur" && (await ordre(page, A, "passer", "survie")).erreur === "version" && lina.recus.length + tom.recus.length === avant);
let r = await (await site("/site/adresses", { method: "POST", headers: { "x-session": e.session }, corps: { id: "survie" } })).json();
const ailleurs = await (await site("/site/adresses", { method: "POST", headers: { "x-session": e.session }, corps: { id: "autre" } })).json();
verifie("adresse : montrée à un membre connecté, pas celle d'un autre serveur", r.adresses?.java === "survie.exemple.fr" && !ailleurs.adresses, [r, ailleurs]);
verifie("le PC ne peut pas se faire passer pour le site", (await dire(tom, { t: "ordre", n: "12345678", pc: A, nom: "arreter", id: "survie" }), tom.recus.filter((m) => m.t === "ordre").length === 2));
await dire(tom, { t: "ticket" });
const ticket = tom.recus.find((m) => m.t === "ticket").ticket;
// PC sorti de veille : nouveau lien, l'ancien traîne encore.
const tom2 = await relier(TOM, CODES.survie); await dire(tom2, bonjour(A, [CODES.survie]));
const muet = await ordre(page, A, "arreter", "survie");
verifie("PC reconnecté après une coupure nette : l'ordre part par le nouveau lien", !muet && tom2.recus.at(-1).nom === "arreter", muet);
// Le PC dit pourquoi il part ; de retour, on n'en parle plus.
const lePc = async () => (await (await site("/site/compte", { headers: { "x-session": e.session } })).json()).pcs.find((p) => p.pc === A);
await dire(tom2, { ...bonjour(A, [CODES.survie]), distance: true }); const present = await lePc();
await dire(tom2, { t: "parti", raison: "veille" }); const absent = await lePc(), tard = await ordre(page, A, "arreter", "survie");
await dire(tom2, bonjour(A, [CODES.survie])); const revenu = await lePc();
verifie("PC en veille : le site sait pourquoi, l'ordre est refusé, et le retour l'efface", present.ouvert && present.distance === true && !absent.ouvert && absent.parti === "veille" && tard?.erreur === "ferme" && revenu.ouvert && !revenu.parti && revenu.distance === undefined, { present, absent, tard, revenu });
verifie("ticket de la fenêtre : une seule fois", (await entrer({ ticket })).ok && (await entrer({ ticket })).erreur === "ticket");
verifie("les routes du compte ne se joignent pas de l'extérieur", (await appel("/compte/lire", { method: "POST", headers: { "x-code": CODES.survie }, corps: { secret: "x" } })).status === 404
  && [401, 403, 404].includes((await appel("/site/compte/entrer", { method: "POST", corps: { phrase: TOM } })).status));
const sansCode = async (cle) => (await appel("/canal", { headers: { upgrade: "websocket", "x-admin": cle, "x-compte": createHash("sha256").update("cloudex-site:premier").digest("hex") } }));
verifie("avant le premier serveur : la clé d'admin relie ce PC, une autre non", !!(await sansCode("admin")).webSocket && (await sansCode("autre")).status === 401);
// Un deuxième PC passe dans un autre compte : l'ancien ne le voit plus.
const C = "c".repeat(32), trois = await relier(TOM, CODES.survie); await dire(trois, bonjour(C, [CODES.survie])); await dire(trois, { t: "quitter" });
verifie("PC passé dans un autre compte : plus dans l'ancien, plus d'ordre", (await ordre(page, C, "arreter", "survie")).erreur === "pc" && trois.ferme === 1000);
// Registre effacé de R2 : le PC qui redit bonjour ne fait pas oublier au compte les codes qu'il y a rangés.
{
  const la = registre, quatre = await relier(TOM, CODES.survie), lire = async () => (await site("/site/compte", { headers: { "x-session": e.session } })).json();
  registre = null;
  await dire(quatre, bonjour(A, [CODES.survie]));
  const sans = await lire();
  registre = la;
  const avec = await lire();
  verifie("registre effacé : la page reste reliée, et le compte retrouve ses serveurs ensuite", quatre.ferme === 4003 && sans.relie && sans.erreur === "registre" && !sans.serveurs.length && avec.serveurs.join() === "survie", [quatre.ferme, sans, avec]);
}
// L'admin change le code : ce compte perd le serveur tout de suite.
{
  const de = (ip, phrase) => site("/site/compte/entrer", { method: "POST", headers: { "x-ip-visiteur": ip }, corps: { phrase } }).then((r) => r.status);
  const mot = (i) => String.fromCharCode(97 + i), vus = [];
  for (let i = 0; i < 25; i++) vus.push(await de("2001:db8:1:2::" + i, "loup lune sable nuit"));   // un PC pas encore dans le compte : la page redonne sa phrase
  for (let i = 0; i < 19; i++) vus.push(await de("2001:db8:1:2::" + i, "loup lune sable " + mot(i)));
  const trop = await de("2001:db8:1:2:9::1", TOM), voisin = await de("2001:db8:1:3::1", TOM);
  verifie("20 phrases fausses d'un même réseau : même la bonne attend, ailleurs elle ouvre", vus.every((x) => x === 403) && trop === 429 && voisin === 200, [vus, trop, voisin]);
}
registre.serveurs.survie.code = "NEUF-NEUF-NEUF"; await relier(TOM, "NEUF-NEUF-NEUF");
const c = await (await site("/site/compte", { headers: { "x-session": e.session } })).json();
verifie("code changé par l'admin : plus d'ordre, plus dans le compte", (await ordre(page, A, "arreter", "survie")).erreur === "serveur" && c.relie && !c.serveurs.length, c);
await site("/site/compte/sortir", { method: "POST", headers: { "x-session": e.session }, corps: {} });
verifie("déconnecté : la page ouverte est coupée et la connexion ne sert plus", page.ferme === 4001 && !(await (await site("/site/compte", { headers: { "x-session": e.session } })).json()).relie, page.ferme);
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
