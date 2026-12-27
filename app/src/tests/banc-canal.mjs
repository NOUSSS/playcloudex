// Banc de « piloter depuis le site » (worker/canal.js) : le vrai Worker en mémoire, de faux WebSockets.
// Usage : node --import wasm-loader.mjs banc-canal.mjs <cloudex-serveurs.js>
import { createHash } from "node:crypto";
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
let page = await ouvrir(e.session);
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
{
  const de = (ip, phrase) => site("/site/compte/entrer", { method: "POST", headers: { "x-ip-visiteur": ip }, corps: { phrase } }).then((r) => r.status);
  const mot = (i) => String.fromCharCode(97 + i), vus = [];
  for (let i = 0; i < 25; i++) vus.push(await de("2001:db8:1:2::" + i, "loup lune sable nuit"));   // un PC pas encore dans le compte : la page redonne sa phrase
  for (let i = 0; i < 19; i++) vus.push(await de("2001:db8:1:2::" + i, "loup lune sable " + mot(i)));
  const trop = await de("2001:db8:1:2:9::1", TOM), voisin = await de("2001:db8:1:3::1", TOM);
  verifie("20 phrases fausses d'un même réseau : même la bonne attend, ailleurs elle ouvre", vus.every((x) => x === 403) && trop === 429 && voisin === 200, [vus, trop, voisin]);
}
// Connexions au site : nommées d'après leur appareil, coupées une par une ; la fenêtre Cloudex garde la sienne à chaque ticket.
{
  const lire = (session) => site("/site/compte/securite", { headers: { "x-session": session } }).then((r) => r.json());
  const avec = async (ua, corps, session = "") => (await (await site("/site/compte/entrer", { method: "POST", headers: { "x-appareil": ua, "x-session": session }, corps })).json()).session;
  const WIN = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36";
  const lien = await relier(TOM, CODES.survie); await dire(lien, bonjour(A, [CODES.survie]));
  const unTicket = async () => { await dire(lien, { t: "ticket" }); return lien.recus.filter((m) => m.t === "ticket").at(-1).ticket; };
  const tel = await avec("Mozilla/5.0 (iPhone; CPU iPhone OS 19_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/19.2 Mobile/15E148 Safari/604.1", { phrase: TOM });
  const fen = await avec(WIN, { ticket: await unTicket(), appli: true }), encore = await avec(WIN, { ticket: await unTicket(), appli: true }, fen);
  const l = (await lire(tel)).connexions, noms = l.map((x) => x.nom);
  verifie("connexions : le téléphone et la fenêtre Cloudex ont leur nom, un nouveau ticket ne fait pas une connexion de plus", encore === fen && l[0].ici && l[0].nom === "Safari sur iPhone" && l[0].logo === "apple" && noms.filter((x) => x === "Cloudex sur Windows").length === 1 && !JSON.stringify(l).includes(fen.split(".")[1]), l);
  const pageFen = await ouvrir(fen), reste = await unTicket();
  await site("/site/compte/couper", { method: "POST", headers: { "x-session": tel }, corps: { id: l.find((x) => x.nom === "Cloudex sur Windows").id } });
  verifie("connexion coupée depuis une autre : sa page se ferme, son témoin et les tickets en attente ne valent plus rien", pageFen.ferme === 4001 && (await lire(fen)).erreur === "session" && !(await entrer({ ticket: reste })).ok && (await lire(tel)).connexions.length === l.length - 1, pageFen.ferme);
  await site("/site/compte/couper", { method: "POST", headers: { "x-session": tel }, corps: { id: "autres" } });
  verifie("tout couper sauf ici", (await lire(tel)).connexions.length === 1 && page.ferme === 4001, page.ferme);
}
// La phrase : jamais dans une réponse que personne n'a acceptée sur le PC, et seulement à la page qui l'a demandée.
{
  const VIEUX = "vent sable lune loup", NEUF = "bois nuit rose chat", D = "d".repeat(32), E2 = "e".repeat(32);
  const pc = await relier(VIEUX, CODES.survie), autre = await relier(VIEUX, CODES.survie);
  await dire(pc, { ...bonjour(D, [CODES.survie]), sait: ["compteLire"] }); await dire(autre, bonjour(E2, [CODES.survie]));
  const s1 = (await entrer({ phrase: VIEUX })).session, p1 = await ouvrir(s1), p2 = await ouvrir((await entrer({ phrase: VIEUX })).session);
  const demander = async (nom) => { await ordre(p1, D, nom); p2.recus.length = 0; await dire(pc, { t: "reponse", n: pc.recus.at(-1).n, ok: true, phrase: VIEUX }); return [p1, p2].map((p) => p.recus.find((m) => m.t === "reponse")); };
  const [avant] = await demander("compteLire");
  await dire(pc, { ...bonjour(D, [CODES.survie]), sait: ["phraseMontrer"] });
  const [mienne, sienne] = await demander("phraseMontrer");
  verifie("phrase : retenue si le Cloudex est trop ancien pour demander un oui, donnée à la seule page qui l'a demandée", avant?.ok && !avant.phrase && mienne?.phrase === VIEUX && !sienne, [avant, mienne, sienne]);
  await ordre(p1, D, "phraseMontrer"); const n = pc.recus.at(-1).n; p1.close(1000); const retour = await ouvrir(s1);
  await dire(pc, { t: "reponse", n, ok: true, phrase: VIEUX });
  verifie("phrase : la page qui l'a demandée la reçoit même reconnectée entre-temps", retour.recus.some((m) => m.phrase === VIEUX) && !p2.recus.some((m) => m.phrase), retour.recus);
  const neuf = await relier(NEUF, CODES.survie); await dire(neuf, bonjour(D, [CODES.survie]));
  await dire(pc, { t: "quitter", phraseChangee: true });
  await dire(autre, bonjour(E2, [CODES.survie]));   // l'autre PC reparle avant d'avoir vu la fermeture
  verifie("phrase changée : l'ancienne n'ouvre plus ni page ni PC, la nouvelle marche", pc.ferme === 1000 && autre.ferme === 4005 && retour.ferme === 4001 && p2.ferme === 4001 && (await relier(VIEUX, CODES.survie)) === 410
    && (await entrer({ phrase: VIEUX })).erreur === "inconnu" && (await entrer({ phrase: NEUF })).ok, [pc.ferme, autre.ferme, retour.ferme, p2.ferme]);
}
// Inviter, tous les PC éteints : le site donne le lien à qui en a la permission, et à personne d'autre.
{
  const inviter = async (session, id = "survie") => { const r = await site("/site/compte/invitation", { method: "POST", headers: { "x-session": session }, corps: { id } }); return { statut: r.status, ...(await r.json()) }; };
  const regler = (corps) => appel("/admin/droits", { method: "POST", headers: { "x-admin": "admin" }, corps: { id: "survie", ...corps } });
  const CHEF = "mer pont clef roue", sha = (m) => createHash("sha256").update("cloudex-site:" + m).digest("hex");
  const entrerAvec = async (mots, pc) => { const w = await relier(mots, CODES.survie); await dire(w, bonjour(pc, [CODES.survie])); await dire(w, { t: "parti", raison: "quitte" }); return (await entrer({ phrase: mots })).session; };
  const t = await entrerAvec(TOM, A), chef = await entrerAvec(CHEF, "f".repeat(32));
  for (const [mots, plus] of [[TOM, {}], [CHEF, { "x-admin": "admin" }]]) await appel("/acces/jeton", { method: "POST", headers: { "x-code": CODES.survie, "x-compte": sha(mots), "cf-connecting-ip": "203.0.113.7", ...plus }, corps: { pseudo: mots } });
  const sans = await inviter(t), admin = await inviter(chef), ailleurs = await inviter(chef, "autre"), faux = await inviter(chef.slice(0, -4) + "0000"), rien = await inviter("");
  await regler({ qui: "tous", droits: { inviter: true } });
  const avec = await inviter(t), gens = (await (await appel("/admin/droits?id=survie", { headers: { "x-admin": "admin" } })).json()).gens;
  await regler({ qui: gens.find((g) => g.pseudo === TOM).qui, droits: { inviter: false } });
  const retire = await inviter(t);
  verifie("inviter, PC éteints : l'admin et qui en a la permission ont le lien", admin.code === CODES.survie && avec.ok && avec.code === CODES.survie, [admin, avec]);
  verifie("inviter, PC éteints : ni sans permission, ni retirée à lui seul, ni pour un autre serveur, ni sans connexion",
    [sans, retire, ailleurs, faux, rien].map((x) => x.erreur).join() === "droit,droit,serveur,session,session" && ![sans, retire, ailleurs, faux, rien].some((x) => x.code), [sans, retire, ailleurs, faux, rien]);
  // Repères : le compte ou le code, jamais la seule connexion (203.0.113.7 est celle de leurs Cloudex).
  const poser = async (session, id = "survie") => (await site("/site/reperes", { method: "POST", headers: { "x-session": session, "x-ip-visiteur": "203.0.113.7" }, corps: { id, action: "ajouter", repere: { nom: "Maison", type: "maison", dim: "overworld", x: 1, y: 64, z: 2 } } })).status;
  const poses = [await poser(t), await poser(""), await poser(t, "autre")], vus = (await (await site("/site/mes-serveurs", { headers: { "x-ip-visiteur": "203.0.113.7" } })).json()).serveurs.map((x) => x.id);
  verifie("même connexion, sans compte ni code : voit le serveur, ne change pas les repères", poses.join() === "200,403,403" && vus.join() === "survie", [poses, vus]);
  // « Laisser entrer » : un pseudo pris, d'une autre connexion.
  const avecCode = (chemin, corps) => appel(chemin, { method: "POST", headers: { "x-code": CODES.survie, "cf-connecting-ip": "203.0.113.7" }, corps }).then((x) => x.json());
  const jouer = (pseudo, ip) => avecCode("/direct/entree", { pseudo, ip, nom: "survie.exemple.fr", verifie: false });
  const moi = async (corps, session = "", id = "survie", ip = "198.51.100.9") => { const x = await site("/site/cestmoi", { method: "POST", headers: { "x-session": session, "x-ip-visiteur": ip }, corps: { id, ...corps } }); return { statut: x.status, ...(await x.json()) }; };
  await avecCode("/prendre", { machine: "pc-hote", pseudo: "Hote" });
  await jouer("Malo", "198.51.100.1"); const bloque = await jouer("Malo", "198.51.100.2"), sansRien = await moi({}), l = (await moi({ code: CODES.survie })).essais;
  const etat = JSON.stringify(await (await appel("/etat", { headers: { "x-code": CODES.survie } })).json());
  verifie("laisser entrer : l'essai refusé se voit avec le code, jamais sans, ni son IP", bloque.raison === "pris" && sansRien.erreur === "code" && (await moi({}, t, "autre")).erreur === "code" && l.length === 1 && l[0].pseudo === "Malo" && !(etat + JSON.stringify(l)).includes("198.51.100"), [bloque, sansRien, l]);
  const dOu = []; for (const ip of ["198.51.100.2", "198.51.100.9", "2001:db8::1"]) dOu.push((await moi({}, t, "survie", ip)).essais[0].ici);
  verifie("laisser entrer : la page sait si l'essai vient de sa connexion, d'une autre, ou ne peut pas le dire", JSON.stringify(dOu) === "[true,false,null]", dOu);
  const vieux = await moi({ code: CODES.survie, pseudo: "Malo", quand: l[0].quand - 1 }), encore = await jouer("Malo", "198.51.100.2");
  const oui = await moi({ pseudo: "Malo", quand: (await moi({}, t)).essais[0].quand }, t);
  verifie("laisser entrer : il entre d'ici ensuite, pas d'ailleurs, et un essai qui n'est plus celui montré est refusé", vieux.erreur === "essai" && !encore.entre && oui.ok && (await jouer("Malo", "198.51.100.2")).entre && !(await jouer("Malo", "198.51.100.3")).entre && !(await moi({}, t)).essais.some((x) => x.quand === l[0].quand), [vieux, encore, oui]);
  await jouer("Malo", "198.51.100.5"); await jouer("Malo", "198.51.100.6");
  const deux = (await moi({}, t, "survie", "2001:db8::1")).essais[0], force = await moi({ pseudo: "Malo", quand: deux.quand }, t, "survie", "2001:db8::1");
  const sien = (await moi({}, t, "survie", "198.51.100.5")).essais[0], ouvre = await moi({ pseudo: "Malo", quand: sien.quand }, t, "survie", "198.51.100.5");
  verifie("laisser entrer : deux connexions ont tapé ce pseudo, seule celle de la page s'ouvre", deux.plusieurs && force.erreur === "plusieurs" && sien.ici && ouvre.ok && (await jouer("Malo", "198.51.100.5")).entre && !(await jouer("Malo", "198.51.100.6")).entre, [deux, force, sien, ouvre]);
  await jouer("Hote", "198.51.100.4"); const q = (await moi({}, t)).essais.find((x) => x.pseudo === "Hote").quand, vole = await moi({ code: CODES.survie, pseudo: "Hote", quand: q }), lui = await moi({ pseudo: "Hote", quand: q }, chef);
  verifie("laisser entrer : le pseudo de l'hôte ne s'ouvre pas avec le lien, seulement par l'admin", vole.erreur === "garde" && lui.ok, [vole, lui]);
  // Agents IA, « Autoriser l'IA » éteint.
  const ia = async (mots, quoi) => (await env.COORD.get("survie").fetch(new Request("https://coordinateur/ia", { method: "POST", headers: { "x-salon": "survie", "x-compte": sha(mots) }, body: JSON.stringify({ quoi }) }))).json();
  const lit = [await ia(CHEF, "etat"), await ia(TOM, "etat"), await ia(CHEF, "blocs"), await ia(CHEF, "construire"), await ia(CHEF, "annuler"), await ia(TOM, "blocs")];
  verifie("agent IA pas autorisé : celui de l'admin lit sans construire, celui d'un pote rien", lit[0].ia && lit[0].construit === false && !lit[1].ia && lit.slice(2).map((x) => x.erreur).join() === "direct,ia,ia,ia", lit);
  const range = JSON.stringify([...objets].filter(([k]) => k.startsWith("#compte:")).map(([, o]) => o.compte.c));
  verifie("compte : l'empreinte de la phrase n'est jamais rangée en clair", range.includes("sceau") && !range.includes(sha(TOM)), null);
}
// CLE_SITE renouvelée : un navigateur connecté avant retrouve son compte sans rien voir ; un compte qui a seulement le même PC, jamais.
{
  const MOI = "lac brume sapin loutre", AUTRE = "quai voile phare ancre", P = "9".repeat(32), sha = (m) => createHash("sha256").update("cloudex-site:" + m).digest("hex");
  const passer = async (mots) => { const w = await relier(mots, CODES.survie); await dire(w, bonjour(P, [CODES.survie])); await dire(w, { t: "parti", raison: "quitte" }); return (await entrer({ phrase: mots })).session; };
  const lire = async (session, plus) => (await site("/site/compte", { headers: { "x-session": session, "x-cle-avant": "avant", ...plus } })).json();
  const inviter = async (session) => (await site("/site/compte/invitation", { method: "POST", headers: { "x-session": session, "x-cle-avant": "avant" }, corps: { id: "survie" } })).json();
  const compteDe = (session) => objets.get("#compte:" + session.split(".")[0]).compte.c;
  env.CLE_SITE = "avant"; objets.delete("#compte:pcs");
  const site2 = (chemin, o = {}) => appel(chemin, { ...o, headers: { "x-site-cle": "avant", "x-ip-visiteur": "203.0.113.5" } });
  const vieille = async (mots, sceau) => { const w = await relier(mots, CODES.survie); await dire(w, bonjour(P, [CODES.survie])); await dire(w, { t: "parti", raison: "quitte" }); const s = (await (await site2("/site/compte/entrer", { method: "POST", corps: { phrase: mots } })).json()).session; if (!sceau) delete compteDe(s).sceau; return s; };
  const mien = await vieille(MOI), clique = await vieille(MOI), sien = await vieille(AUTRE);
  const PERDU = "tapis cerf orge lampe", perdu = await vieille(PERDU, true), DEUX = "herbe tigre lune sel", deux = await vieille(DEUX, true), seul = await vieille("ours pain fil cle", true);
  objets.delete("#compte:pcs"); env.CLE_SITE = "cle";
  await passer(MOI);
  const enChef = (mots) => appel("/acces/jeton", { method: "POST", headers: { "x-code": CODES.survie, "x-admin": "admin", "x-compte": sha(mots), "cf-connecting-ip": "203.0.113.7" }, corps: { pseudo: "Moi" } });
  await enChef(MOI);
  const etranger = await inviter(sien), avantPage = await ouvrir(mien), direct = await inviter(clique), page = await ouvrir(mien), w = await relier(MOI, CODES.survie);
  await dire(w, bonjour(P, [CODES.survie])); await dire(w, { t: "ticket" });
  const ticket = w.recus.find((m) => m.t === "ticket").ticket, meme = await lire(mien, { "x-ticket": ticket.split(".")[0] });
  verifie("clé du site renouvelée : « Inviter » donne le lien, la page ouverte se relie et voit le PC, et son ticket est du même compte",
    direct.code === CODES.survie && avantPage.ferme === 4006 && page.recus.at(-1).pcs[0].ouvert && meme.meme && meme.pcs[0].ouvert, [direct, avantPage.ferme, page.recus.at(-1), meme]);
  verifie("clé du site renouvelée : le même PC dans le compte d'un autre ne prouve rien", etranger.erreur === "inconnu" && !etranger.pcs && !compteDe(sien).suite && (await lire(sien, { "x-ticket": ticket.split(".")[0] })).meme === false, etranger);
  await passer(DEUX); await enChef(DEUX);
  const ensemble = await Promise.all([lire(deux), lire(deux), inviter(deux)]), apres = await relier(DEUX, CODES.survie);
  verifie("clé du site renouvelée, ancien sceau, trois demandes à la fois : le compte marche toujours", ensemble[0].relie && ensemble[1].relie && ensemble[2].code === CODES.survie && (await lire(deux)).relie && apres !== 421, [ensemble, apres]);
  verifie("clé du site renouvelée, PC pas encore revenu : « Inviter » le dit", (await inviter(seul)).erreur === "inconnu", await inviter(seul));
  const la = await passer(PERDU); await new Promise((f) => setTimeout(f, 5));
  await site("/site/compte/couper", { method: "POST", headers: { "x-session": la }, corps: { id: "autres" } });
  verifie("clé du site renouvelée : « couper toutes les autres » vaut aussi pour celles d'avant", !(await lire(perdu)).relie && (await lire(la)).relie);
  await site("/site/compte/couper", { method: "POST", headers: { "x-session": mien }, corps: { id: "autres" } });
  verifie("clé du site renouvelée : une connexion coupée l'est aussi sous l'ancien nom", (await lire(mien)).relie && !(await lire(clique)).relie);
}
// L'admin change le code : ce compte perd le serveur tout de suite.
Object.assign(e, await entrer({ phrase: TOM })); page = await ouvrir(e.session);
// Site refait sous un cloud en place : il entre par PREUVE_SITE, et le navigateur connecté avant garde son compte.
{
  env.PREUVE_SITE = "neuve";
  const tour = await relier(TOM, CODES.survie); await dire(tour, bonjour(A, [CODES.survie]));
  const voir = async (cle) => (await site("/site/compte", { headers: { "x-session": e.session, "x-site-cle": cle } })).json(), neuf = await voir("neuve"), vieux = await voir("cle");
  verifie("site refait : même compte, son PC s'y voit, et l'ancienne clé n'ouvre plus", neuf.relie && neuf.pcs.some((p) => p.pc === A && p.ouvert) && vieux.erreur === "site", [neuf, vieux]);
  delete env.PREUVE_SITE;
}
registre.serveurs.survie.code = "NEUF-NEUF-NEUF"; await relier(TOM, "NEUF-NEUF-NEUF");
const c = await (await site("/site/compte", { headers: { "x-session": e.session } })).json();
verifie("code changé par l'admin : plus d'ordre, plus dans le compte", (await ordre(page, A, "arreter", "survie")).erreur === "serveur" && c.relie && !c.serveurs.length, c);
await site("/site/compte/sortir", { method: "POST", headers: { "x-session": e.session }, corps: {} });
verifie("déconnecté : la page ouverte est coupée et la connexion ne sert plus", page.ferme === 4001 && !(await (await site("/site/compte", { headers: { "x-session": e.session } })).json()).relie, page.ferme);
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
