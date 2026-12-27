// Banc « qui peut entrer » et connexion directe : Worker cloudex-serveurs en mémoire, faux DNS de Cloudflare,
// fausse prise du Worker vers le PC de l'hôte.
import http from "node:http";
import { readFileSync } from "node:fs";
const [, , cheminWorker] = process.argv;
const mod = await import(cheminWorker);
const W = mod.default, Coordinateur = mod.Coordinateur;
const objets = new Map();
const gz = async (o) => new Uint8Array(await new Response(new Blob([JSON.stringify(o)]).stream().pipeThrough(new CompressionStream("gzip"))).arrayBuffer());
const SEAU = {
  async get(k) { if (!objets.has(k)) return null; const v = objets.get(k);
    return { body: new Blob([v]).stream(), async text() { return typeof v === "string" ? v : new TextDecoder().decode(v); },
      async json() { return JSON.parse(await this.text()); } }; },
  async head(k) { return objets.has(k) ? { key: k, size: 1 } : null; },
  async put(k, v) { objets.set(k, v); return { key: k }; },
  async delete(k) { objets.delete(k); },
  async list({ prefix = "" } = {}) { return { objects: [...objets.keys()].filter(k => k.startsWith(prefix)).map(key => ({ key })), truncated: false }; },
};
const instances = new Map();
const env = { SEAU, ADMIN: "admin-test", DOMAINE: "exemple.fr", ZONE_DNS: "zone-essai", SITE: "https://cloudex.exemple.fr" };
env.COORD = { idFromName: (n) => n, get: (id) => { if (!instances.has(id)) { const st = new Map();
  instances.set(id, new Coordinateur({ storage: { get: async k => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); }, setAlarm: async () => {} }, blockConcurrencyWhile: (f) => f() }, env)); }
  const o = instances.get(id); return { fetch: (r) => o.fetch(r) }; } };
// Registre : petit-bois sur e2 (25602), monde avec usercache (Ami, Copain, .Xboxeur, Intrus banni).
// Il garde les restes du temps du relais, qui ne doivent plus servir à rien.
objets.set("registre/serveurs.json", JSON.stringify({
  serveurs: { "petit-bois": { nom: "Petit Bois", code: "CODEPAL99", relais: "e2", dns: "petit-bois.exemple.fr", playit: "cle-playit-gardee" },
    "monde-pal": { nom: "Monde Pal", code: "CODEPALW77", jeu: "palworld", relais: "e5", dns: "monde-pal.exemple.fr" } },
  relais: { hote: "203.0.113.9", dns: "relais.exemple.fr", port: 2333, cle: "x", emplacements: {
    e2: { jeton: "0".repeat(32), java: 25602, bedrock: 19202 }, e5: { jeton: "1".repeat(32), java: 25605, bedrock: 19205 } } },
}));
const h1 = "a".repeat(64), h2 = "b".repeat(64);
objets.set("petit-bois/objets/" + h1, await gz([{ name: "Ami", uuid: "1" }, { name: "Copain", uuid: "2" }, { name: ".Xboxeur", uuid: "3" }, { name: "Intrus", uuid: "4" }]));
objets.set("petit-bois/objets/" + h2, await gz([{ name: "Intrus", uuid: "4" }]));
objets.set("petit-bois/mondes/3.json", JSON.stringify({ fichiers: { "usercache.json": { h: h1 }, "banned-players.json": { h: h2 } } }));
// génération 3 : on la pose dans le Coordinateur
env.COORD.get("petit-bois");
await instances.get("petit-bois").charger(); instances.get("petit-bois").s.generation = 3;


const demander = async (chemin, corps, entetes) => {
  try {
    const x = await W.fetch(new Request("https://banc" + chemin, { method: corps ? "POST" : "GET", headers: { "content-type": "application/json", ...entetes }, body: corps ? JSON.stringify(corps) : undefined }), env, {});
    return { statut: x.status, j: await x.json().catch(() => null) };
  } catch (e) { return { statut: 500, j: { exception: String(e && e.name) } }; }
};
const code = { "x-code": "CODEPAL99" }, codePal = { "x-code": "CODEPALW77" };
const appel = (chemin, corps) => demander(chemin, corps, code);
const sansCode = (chemin, corps) => demander(chemin, corps, {});
const admin = (chemin, corps) => demander(chemin, corps, { "x-admin": "admin-test" });
const depuis = (ip, chemin, corps, cle = code) => demander(chemin, corps, { ...cle, "cf-connecting-ip": ip });
// La question que pose le plugin de l'hôte à chaque connexion Java.
const NOM = "petit-bois.exemple.fr";
const entrer = async (pseudo, { ip = "5.6.7.1", nom = NOM } = {}) => (await appel("/direct/entree", { pseudo, ip, nom })).j;
let ok = 0, ko = 0;
const verifie = (n, c, d) => { if (c) { ok++; console.log("OK   ", n); } else { ko++; console.log("ECHEC", n, String(JSON.stringify(d)).slice(0, 400)); } };

let r = await appel("/etat"), t;
const noms = (r.j.acces && r.j.acces.joueurs || []).map((j) => j.pseudo).sort();
verifie("liste amorcée sans le banni", JSON.stringify(noms) === JSON.stringify([".Xboxeur", "Ami", "Copain"]), r.j.acces);
verifie("banni dans les refusés", r.j.acces.refuses.some((x) => x.pseudo === "Intrus"), r.j.acces);
t = await entrer("Inconnu");
verifie("pseudo jamais vu : entre tout seul", t.entre === true, t);
r = await appel("/etat");
verifie("aucune demande dans l'appli, il est sur la liste", r.j.acces.demandes.length === 0 && r.j.acces.joueurs.some((j) => j.pseudo === "Inconnu"), r.j.acces);
verifie("pas d'IP dans /etat", !JSON.stringify(r.j).includes("5.6.7.1"), r.j.acces);
t = await entrer("Inconnu", { ip: "5.6.7.9" });
verifie("son pseudo pris depuis une autre IP : refusé", !t.entre && t.raison === "pris", t);
t = await entrer("Ami");
verifie("pseudo d'un ami connu depuis une IP inconnue : refusé", !t.entre && t.raison === "pris", t);
r = await appel("/acces/decider", { pseudo: "Ami", decision: "accepter", par: "Kenzo92" });
verifie("accepter (liste des refusés) marche encore", r.statut === 200, r.j);
// L'ami arrive depuis la connexion où son appli Cloudex s'est signalée : il entre.
r = await depuis("5.6.7.1", "/acces/jeton", { pseudo: "Ami" });
verifie("l'appli se signale", r.statut === 200 && r.j.ok === true, r);
t = await entrer("Ami");
verifie("ami connu, appli vue sur cette connexion : entre", t.entre === true, t);
t = await entrer("Intrus", { ip: "5.6.7.8" });
verifie("banni : refusé", !t.entre && t.raison === "refuse", t);
t = await entrer("NouveauPote");
verifie("appli vue sur cette connexion : un nouveau pseudo entre", t.entre === true, t);
r = await appel("/etat");
verifie("et il est ajouté à la liste (par appli)", r.j.acces.joueurs.some((j) => j.pseudo === "NouveauPote" && j.appli), r.j.acces.joueurs);
// L'IPv6 d'un PC change, son /64 reste.
await depuis("2a01:cb00:1:2::aaaa", "/acces/jeton", { pseudo: "Ami" });
t = await entrer("Ami", { ip: "2a01:cb00:1:2:1111:2222:3333:4444" });
verifie("même connexion IPv6, autre adresse : entre", t.entre === true, t);
t = await entrer("Ami", { ip: "2a01:cb00:1:3::1" });
verifie("autre connexion IPv6 : pseudo pris", !t.entre && t.raison === "pris", t);
// Refus
r = await appel("/acces/decider", { pseudo: "NouveauPote", decision: "retirer" });
verifie("retirer : il passe dans les refusés", !r.j.acces.joueurs.some((j) => j.pseudo === "NouveauPote") && r.j.acces.refuses.some((j) => j.pseudo === "NouveauPote"), r.j.acces);
await entrer("Geneur", { ip: "5.6.7.6" });
await appel("/acces/decider", { pseudo: "Geneur", decision: "retirer", par: "Kenzo92" });
t = await entrer("Geneur", { ip: "5.6.7.6" });
verifie("joueur retiré : ne rentre plus tout seul", !t.entre && t.raison === "refuse", t);
t = await entrer("AutrePseudo", { ip: "5.6.7.6" });
verifie("ni sous un autre pseudo depuis sa connexion", !t.entre && t.raison === "refuse", t);
await appel("/acces/decider", { pseudo: "Geneur", decision: "accepter", par: "Kenzo92" });
t = await entrer("Geneur", { ip: "5.6.7.6" });
verifie("repris : rentre depuis sa connexion", t.entre === true, t);
// Page Joueurs : bannir et débannir passent aussi par la garde.
await appel("/acces/decider", { pseudo: "geneur", decision: "bannir" });
t = [await entrer("GENEUR", { ip: "5.6.7.6" }), await entrer("Geneur2", { ip: "5.6.7.6" })];
verifie("banni : ni lui ni un autre pseudo de sa connexion", t.every((x) => !x.entre && x.raison === "refuse"), t);
await appel("/acces/decider", { pseudo: "Geneur", decision: "bannir" });
await appel("/acces/decider", { pseudo: "Geneur", decision: "debannir" });
t = await entrer("Geneur", { ip: "5.6.7.6" });
verifie("banni deux fois puis débanni : rentre depuis sa connexion", t.entre === true, t);
await appel("/acces/decider", { pseudo: "Copain", decision: "bannir" });
await appel("/acces/decider", { pseudo: "Copain", decision: "debannir", par: "Kenzo92" });
t = await entrer("Copain", { ip: "5.6.7.5" });
verifie("pseudo gardé, banni puis débanni : toujours gardé", t.raison === "pris" && t.cas === "garde", t);
await appel("/acces/decider", { pseudo: "JamaisVu", decision: "bannir" });
t = [await entrer("JamaisVu", { ip: "5.6.7.5" })];
await appel("/acces/decider", { pseudo: "JamaisVu", decision: "debannir" });
t.push(await entrer("JamaisVu", { ip: "5.6.7.5" }));
verifie("banni sans connexion notée, puis débanni", !t[0].entre && t[1].entre === true, t);
// Une garde récente dit si les comptes sont vérifiés (« verifie ») ; sans eux, le pseudo fait le joueur, majuscules comprises.
const recent = async (pseudo, ip, verifie = false, nom = NOM) => (await appel("/direct/entree", { pseudo, ip, nom, verifie })).j;
const dit = (x, ...mots) => !!x.message && ["titre", "texte", "faire"].every((k) => x.message[k]) && mots.every((m) => JSON.stringify(x.message).includes(m));
await recent("Malo", "7.0.0.1");
t = await recent("malo", "7.0.0.1");
verifie("autre majuscule : refusé, avec le pseudo à remettre", !t.entre && t.raison === "casse" && dit(t, "Écris Malo dans"), t);
r = [await recent("malo", "7.0.0.1"), await recent("Malo", "7.0.0.1"), await recent("Malo", "7.0.0.1")];
verifie("s'il insiste, il entre, et l'inverse aussi", r[0].entre === true && r[1].raison === "casse" && r[2].entre === true, r);
t = await recent("malo", "7.0.0.2");
verifie("d'une autre connexion : pris, sans dire la majuscule", t.raison === "pris" && dit(t, "Petit Bois", "Laisser entrer"), t);
t = [await recent("Malo", "7.0.0.2", true), await recent("Malo", "7.0.0.2")];
verifie("compte vérifié : entre d'ailleurs, sans ouvrir cette connexion", t[0].entre === true && t[1].raison === "pris", t);
t = await recent("MaloTV", "7.0.0.1");
verifie("nouveau pseudo sur une connexion connue : entre du premier coup", t.entre === true, t);
r = await appel("/etat");
verifie("l'hôte voit que c'est peut-être Malo", r.j.acces.joueurs.find((j) => j.pseudo === "MaloTV").peutEtre === "Malo" && !JSON.stringify(r.j.acces).includes("7.0.0."), r.j.acces);
r = await appel("/acces/decider", { pseudo: "MaloTV", ancien: "Malo", decision: "renommer" });
t = [await recent("MaloTV", "7.0.0.1"), await recent("Malo", "7.0.0.1"), await recent("Malo", "7.0.0.3")];
verifie("même joueur : le nouveau entre, l'ancien y renvoie et reste pris", r.statut === 200 && t[0].entre === true && t[1].raison === "renomme" && dit(t[1], "Écris MaloTV") && t[2].raison === "pris", t);
r = await recent("Malo", "7.0.0.1");
verifie("l'ancien pseudo, s'il insiste : entre en neuf", r.entre === true, r);
await recent("Colocataire", "7.0.0.1"); await recent("Colocataire", "7.0.0.1");
r = await appel("/acces/decider", { pseudo: "MaloTV", decision: "bannir" });
t = [await recent("Colocataire", "7.0.0.1"), await recent("malotv", "7.0.0.4"), await recent("Autre", "7.0.0.4")];
verifie("banni : son colocataire joue encore, et l'hôte le sait", t[0].entre === true && r.j.partage.includes("Colocataire"), [t, r.j.partage]);
r = await appel("/acces/decider", { pseudo: "MaloTV", decision: "bannir" });
verifie("déjà banni par le monde envoyé : l'hôte sait encore qui joue sur la même connexion", r.j.partage.includes("Colocataire"), r.j.partage);
verifie("banni d'une autre connexion : elle se ferme aussi", t[1].raison === "refuse" && dit(t[1], "Tu es banni de Petit Bois") && t[2].raison === "refuse" && dit(t[2], "Ta connexion est bannie", "MaloTV"), t);
await appel("/acces/decider", { pseudo: "MaloTV", decision: "debannir" });
t = [await recent("MaloTV", "7.0.0.4"), await recent("MaloTV", "7.0.0.1"), await recent("Autre", "7.0.0.4")];
verifie("débanni : ses connexions rouvrent, celle d'un essai ne lui est pas donnée", t[0].raison === "pris" && t[1].entre === true && t[2].entre === true, t);
r = await appel("/etat");
verifie("les refus sont montrés à l'hôte, sans IP", r.j.acces.essais.some((e) => e.pseudo === "Ami" && e.raison === "pris") && !JSON.stringify(r.j.acces).includes("7.0.0."), r.j.acces.essais);
const dix = []; for (let i = 1; i <= 10; i++) dix.push((await entrer("Flot" + i, { ip: "5.6.7.7" })).entre);
t = await entrer("Flot11", { ip: "5.6.7.7" });
verifie("10 nouveaux pseudos de la même IP dans la journée, pas 11", dix.every(Boolean) && !t.entre && t.raison === "plein", t);
// Bedrock par l'appli qui héberge
r = await appel("/acces/demande", { pseudo: ".Inconnu360" });
verifie("Bedrock jamais vu : noté tout seul", r.j.accepte === true && r.j.acces.joueurs.some(j => j.pseudo === ".Inconnu360") && r.j.acces.demandes.length === 0, r.j);
r = await appel("/acces/demande", { pseudo: ".Xboxeur" });
verifie("Bedrock déjà accepté", r.j.accepte === true, r.j);
r = await appel("/acces/decider", { pseudo: ".Inconnu360", decision: "refuser", par: "Kenzo92" });
verifie("refuser Bedrock", r.j.acces.refuses.some(x => x.pseudo === ".Inconnu360"), r.j.acces);
r = await appel("/acces/demande", { pseudo: ".Inconnu360" });
verifie("Bedrock refusé : reste dehors", r.j.refuse === true && r.j.accepte !== true, r.j);
r = await appel("/acces/demande", { pseudo: ".Éléonore" });
verifie("Bedrock avec un accent : noté", r.j.accepte === true && r.j.acces.joueurs.some((j) => j.pseudo === ".Éléonore"), r.j);
{
  const bedrock = async (pseudo, ip) => (await appel("/direct/entree", { pseudo, ip, nom: NOM, verifie: false, bedrock: true })).j;
  await entrer("Banni360", { ip: "5.6.9.1" });
  await appel("/acces/decider", { pseudo: "Banni360", decision: "bannir" });
  t = [await bedrock(".Inconnu360", "5.6.9.9"), await bedrock(".Tout_Neuf", "5.6.9.1"), await bedrock(".Xboxeur", "5.6.9.1"), await bedrock(".Tout_Neuf", "5.6.9.2")];
  verifie("Bedrock à la garde : refusé banni ou d'une connexion bannie, sinon il entre", t[0].raison === "refuse" && dit(t[0], "Tu es banni") && t[1].raison === "refuse" && dit(t[1], "Ta connexion est bannie", "Banni360") && t[2].entre === true && t[3].entre === true, t);
  r = await appel("/etat");
  verifie("... sans être lié à cette connexion", r.j.acces.joueurs.find((j) => j.pseudo === ".Xboxeur").endroits === 0 && !r.j.acces.joueurs.some((j) => j.pseudo === ".Tout_Neuf"), r.j.acces.joueurs);
  t = [(await appel("/direct/entree", { pseudo: ".Xboxeur", ip: "5.6.9.2", nom: NOM })).statut, (await appel("/direct/entree", { pseudo: "Ami", ip: "5.6.9.2", nom: NOM, bedrock: true })).statut];
  verifie("un point sans Bedrock, ou l'inverse : refusé", t.join() === "400,400", t);
  await appel("/acces/decider", { pseudo: "Banni360", decision: "debannir" });
}
// Robots : l'IP nue de la box.
t = await entrer("Robot", { nom: "82.66.1.2:25565", ip: "5.6.7.2" });
verifie("IP nue de la box : refusé", !t.entre && t.raison === "adresse", t);
t = await entrer("Robot", { nom: null, ip: "5.6.7.2" });
verifie("plugin d'avant (sans adresse tapée) : inconnu refusé", !t.entre && t.raison === "adresse", t);
r = await appel("/etat");
verifie("IP nue : robot pas noté", !r.j.acces.joueurs.some((d) => d.pseudo === "Robot"), r.j.acces.joueurs);
t = await entrer("Ami", { nom: "82.66.1.2" });
verifie("IP nue : un ami connu passe quand même", t.entre === true, t);
t = await entrer("Humain", { nom: "j-" + NOM + ".:25602", ip: "5.6.7.4" });
verifie("par l'adresse IPv6 du serveur (j-) : entre", t.entre === true, t);
// Pseudos et identifiants qui sont aussi des propriétés de tout objet JavaScript (constructor,
// __proto__) : ils ne doivent ni passer pour connus, ni casser l'état, ni désigner un serveur.
r = await appel("/direct/entree", { pseudo: "__proto__", ip: "5.6.7.8", nom: NOM });
verifie("entrée « __proto__ » : refusée", r.statut === 400 && r.j.erreur === "pseudo", r);
r = await appel("/acces/demande", { pseudo: "constructor" });
verifie("demande « constructor » : noté avec son pseudo, sans casser l'état", r.statut === 200 && r.j.accepte === true && r.j.acces.joueurs.some((d) => d.pseudo === "constructor"), r.j);
r = await appel("/acces/decider", { pseudo: "constructor", decision: "refuser", par: "Kenzo92" });
verifie("refuser « constructor » : rangé avec son pseudo", r.statut === 200 && r.j.acces.refuses.some((x) => x.pseudo === "constructor"), r.j && r.j.acces);
await appel("/acces/decider", { pseudo: "constructor", decision: "retirer" });
r = await sansCode("/public/serveur?id=constructor");
verifie("/public/serveur?id=constructor : 404", r.statut === 404, r);
r = await sansCode("/public/tuile?id=petit-bois&dim=constructor&rx=0&rz=0");
verifie("/public/tuile dim=constructor : 400", r.statut === 400, r);

// ------------------------------------------------------------------ connexion directe
const entrees = []; let n = 0;
const api = http.createServer(async (req, res) => {
  const morceaux = []; for await (const m of req) morceaux.push(m);
  const u = new URL(req.url, "http://x"), id = u.pathname.split("/dns_records/")[1];
  let result = null;
  if (req.method === "GET") result = entrees.filter((e) => e.name === u.searchParams.get("name"));
  else if (req.method === "POST") { result = { id: "e" + ++n, ...JSON.parse(Buffer.concat(morceaux)) }; entrees.push(result); }
  else if (req.method === "PATCH") { const e = entrees.find((x) => x.id === id); Object.assign(e, JSON.parse(Buffer.concat(morceaux))); result = e; }
  else if (req.method === "DELETE") entrees.splice(entrees.findIndex((x) => x.id === id), 1);
  res.writeHead(200, { "content-type": "application/json" }); res.end(JSON.stringify({ success: true, result }));
}).listen(0);   // port libre : deux bancs peuvent tourner sur la même machine
await new Promise((ok) => api.once("listening", ok));
env.API_CF = "http://127.0.0.1:" + api.address().port; env.CF_DNS = "jeton"; env.CLE_SITE = "cle-site";
const ouverts = new Set(["82.66.1.2:25602", "82.66.1.2:25610"]);
globalThis.connecterFactice = ({ hostname, port }) => {
  const ok = ouverts.has(hostname + ":" + port);
  const opened = ok ? Promise.resolve() : Promise.reject(new Error("refusé")); opened.catch(() => {});
  let recu = null;
  return { opened, close: async () => {},
    writable: new WritableStream({ write(c) { recu = c; } }),
    // Statut Minecraft, ou réponse HTTP de la signalisation de Geyser (port Bedrock).
    readable: new ReadableStream({ async pull(c) { await new Promise((r) => setTimeout(r, 10));
      const http = recu && new TextDecoder().decode(recu.slice(0, 13)) === "GET /v1/join ";
      c.enqueue(http ? new TextEncoder().encode("HTTP/1.1 200 OK\r\n\r\n{}") : recu && recu[recu.length - 2] === 1 ? new TextEncoder().encode("\x40\x00\x3e{\"version\":{}}") : new Uint8Array()); } }) };
};
const de = (n) => entrees.filter((e) => e.name === n), srvDe = () => entrees.find((e) => e.type === "SRV"), aIpv6 = () => de("j-" + NOM)[0];
const garee = () => de(NOM).length === 1 && de(NOM)[0].type === "A" && de(NOM)[0].content === "192.0.2.1" && srvDe().data.target === NOM && srvDe().data.port === 25602;
const coord = instances.get("petit-bois");
// Du temps du relais : le nom était un CNAME, le SRV visait le relais.
entrees.push({ id: "v1", type: "CNAME", name: NOM, content: "relais.exemple.fr", comment: "[appli:petit-bois]" },
  { id: "v2", type: "CNAME", name: "monde-pal.exemple.fr", content: "relais.exemple.fr", comment: "[appli:monde-pal]" });
await appel("/dns", { bedrockIntegre: true });
await admin("/admin/dns", { id: "monde-pal" });
verifie("personne n'héberge : A garée, SRV vers le nom, plus de CNAME ni de j-", garee() && !aIpv6() && !entrees.some((e) => e.type === "CNAME"), entrees);
const registre = () => JSON.parse(objets.get("registre/serveurs.json"));
const adresses = () => registre().serveurs["petit-bois"].adresses;
verifie("adresse et ports du serveur, rien du relais", adresses().java === NOM && adresses().bedrock === NOM && adresses().portBedrock === "19202" && !JSON.stringify(adresses()).includes("relais"), adresses());
r = await appel("/serveur");
verifie("l'appli reçoit ses ports, sans relais ni clé playit", r.j.relais.hote === null && r.j.relais.java === 25602 && r.j.relais.bedrock === 19202 && !JSON.stringify(r.j).includes("playit"), r.j);
await appel("/dns", { bedrock: "autre.wdn.gg" });
verifie("Bedrock par une adresse Warden : notée", adresses().bedrock === "autre.wdn.gg" && adresses().nethernet === true, adresses());
await appel("/dns", { bedrockIntegre: true });
verifie("Bedrock à son port : même nom que Java, plus de Warden", adresses().bedrock === NOM && !adresses().nethernet, adresses());
r = await admin("/admin/serveur", { id: "neuf", nom: "Neuf", nouveau: true, dns: "neuf", relais: "libre" });
verifie("un nouveau serveur prend le premier numéro libre", r.j.ok && r.j.relais === "e1", r.j);
{
  const sien = { "x-code": r.j.code, "x-compte": "f".repeat(64) }, donnees = async () => Object.entries((await demander("/etat", null, sien)).j.droits).filter(([, v]) => v).map(([k]) => k).join();
  verifie("serveur neuf : un pote peut seulement l'héberger", await donnees() === "heberger", await donnees());
  await admin("/admin/droits", { id: "neuf", qui: "tous", droits: { reglages: true } });
  await admin("/admin/serveur", { id: "neuf", nom: "Neuf" });
  verifie("... et le renommer ne touche pas à ses permissions", await donnees() === "heberger,reglages", await donnees());
}
r = await admin("/admin/serveur", { id: "neuf", dns: "minecraft" });
verifie("« minecraft » reste réservé à Survie Lagon", r.statut === 400 && r.j.erreur === "sous-domaine", r.j);
r = await admin("/admin/serveur", { id: "neuf", relais: "libre" });
verifie("déjà une adresse : pas une seconde", r.statut === 409 && r.j.erreur === "deja-adresse", r.j);
await admin("/admin/supprimer", { id: "neuf" });
verifie("supprimé : son emplacement est rendu, et noté", !registre().supprimes.neuf.relais && registre().supprimes.neuf.relaisAvant === "e1" && !de("neuf.exemple.fr").length, registre().supprimes);
r = await admin("/admin/restaurer", { id: "neuf" });
verifie("restauré : il le reprend", r.j.ok && r.j.relais === "e1", r.j);
verifie("les clés d'avant restent dans le registre", registre().serveurs["petit-bois"].playit === "cle-playit-gardee" && registre().relais.cle === "x", registre());
// Essai de la box avant d'héberger : l'appli écoute et donne son mot, vers l'IP qui appelle seulement.
const mot = "0123456789abcdef0123456789abcdef", ecoutes = new Map(), prise = globalThis.connecterFactice, visees = [];
globalThis.connecterFactice = (a) => { visees.push(a.hostname + ":" + a.port); const m = ecoutes.get(a.hostname + ":" + a.port); if (m === undefined) return prise(a);
  return { opened: Promise.resolve(), close: async () => {}, writable: new WritableStream(), readable: new ReadableStream({ start(c) { c.enqueue(new TextEncoder().encode(m)); } }) }; };
ecoutes.set("82.66.1.7:25602", mot);
r = await depuis("82.66.1.7", "/direct/essai", { port: 25602, mot, ip: "9.9.9.9" });
verifie("essai de la box : port ouvert", r.j.joignable === true && r.j.ip === "82.66.1.7" && !visees.some((v) => v.startsWith("9.9.9.9")), [r.j, visees]);
r = await depuis("82.66.1.7", "/direct/essai", { port: 25602, mot: "f".repeat(32) });
verifie("essai : un autre programme répond à ce port, pas compté", r.j.joignable === false, r.j);
r = await depuis("82.66.1.8", "/direct/essai", { port: 25602, mot });
verifie("essai : box fermée", r.j.ok && r.j.joignable === false, r.j);
r = await depuis("82.66.1.7", "/direct/essai", { port: 22, mot });
verifie("essai : port qui n'est pas à ce serveur, refusé", r.statut === 400, r.j);
ecoutes.set("[2a01:cb00::5]:25005", mot);
r = await depuis("2a01:cb00::5", "/direct/essai", { port: 25005, mot });
verifie("essai en IPv6 : au port de Paper sur le PC, aucune box ne le traduit", r.j.joignable === true, r.j);
r = await depuis("82.66.1.7", "/direct/essai", { port: 25005, mot });
verifie("essai en IPv4 au port du PC : refusé", r.statut === 400, r.j);
// Héberger.
ouverts.add("82.66.1.2:25602"); ouverts.add("82.66.1.2:19202");
let p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", portBedrock: 19202 });
verifie("joignable : A vers la box, SRV inchangé", r.j.direct && r.j.joignable && r.j.bedrock && de(NOM)[0].content === "82.66.1.2" && de(NOM)[0].ttl === 60 && srvDe().data.target === NOM, [r.j, entrees]);
ouverts.delete("82.66.1.2:25602");
await coord.alarm(); await coord.alarm();
r = await appel("/etat");
verifie("port refermé : l'adresse garde la box, /etat le dit sans l'IP", de(NOM)[0].content === "82.66.1.2" && r.j.direct.injoignable === true && !JSON.stringify(r.j).includes("82.66"), [r.j.direct, de(NOM)]);
ouverts.add("82.66.1.2:25602");
await coord.alarm();
r = await appel("/etat");
verifie("port rouvert : plus d'avertissement", r.j.direct && !r.j.direct.injoignable, r.j.direct);
r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.4" });
verifie("nouvelle IP pas encore joignable : le DNS la vise quand même, et le dit", r.j.direct && r.j.joignable === false && de(NOM)[0].content === "82.66.1.4", [r.j, de(NOM)]);
// IPv6 seulement (4G, IPv4 partagée).
ecoutes.clear();
ouverts.add("[2a01:cb00::5]:25005");
r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.4", ip6: "2a01:cb00::5" });
verifie("IPv6 seulement : SRV vers j-, AAAA seule, A du nom garée", r.j.ipv6 && r.j.joignable && aIpv6().type === "AAAA" && de("j-" + NOM).length === 1 && de(NOM)[0].content === "192.0.2.1" && srvDe().data.target === "j-" + NOM && srvDe().data.port === 25005, [r.j, entrees]);
r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", ip6: "2a01:cb00::5" });
verifie("IPv4 revenue : préférée, AAAA partie", r.j.joignable && !r.j.ipv6 && !aIpv6() && de(NOM)[0].content === "82.66.1.2" && srvDe().data.target === NOM && srvDe().data.port === 25602, [r.j, entrees]);
ouverts.add("82.66.1.20:25602");
r = await depuis("82.66.1.21", "/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.20", portBedrock: 19202 });
verifie("la box dit une autre adresse que celle d'où vient l'hôte, et personne n'y répond : rien d'écrit", r.j.direct === false && r.j.raison === "ip" && garee(), [r.j, entrees]);
ouverts.add("82.66.1.21:25602");
r = await depuis("82.66.1.21", "/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.20" });
verifie("l'adresse d'où vient l'hôte répond : c'est elle, pas celle de la box", r.j.joignable && de(NOM)[0].content === "82.66.1.21", [r.j, entrees]);
await appel("/liberer", { jeton: p.j.jeton });
verifie("arrêt : adresse garée, jamais effacée", garee() && !aIpv6(), entrees);
p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2" });
const tenu = coord.s.verrou;
coord.s.verrou = null;
await admin("/admin/dns", { id: "petit-bois" });
verifie("place rendue, adresse pas encore garée : la synchro ne vise plus l'hôte", garee(), de(NOM));
coord.s.verrou = tenu;
coord.s.verrou.signal = Date.now() - 2 * 60 * 1000;
await coord.alarm();
verifie("hôte muet : adresse garée", garee() && coord.s.direct === null, [de(NOM), coord.s.direct]);
await appel("/liberer", { jeton: p.j.jeton });
// Commandes op, ban et pardon tapées dans la console : suivies au monde envoyé. L'hôte a son pseudo réservé.
{
  const h = await appel("/prendre", { machine: "pc-hote", pseudo: "Hote" }), poser = async (n, o) => { const c = n.repeat(64); objets.set("petit-bois/objets/" + c, await gz(o)); return { h: c, t: 1 }; };
  let base = coord.s.generation;
  const envoyer = async (fichiers) => { const x = await appel("/monde", { jeton: h.j.jeton, base, fichiers }); base = x.j.generation; return x; };
  await recent("Tricheur", "7.0.1.1");
  const fin = (d) => new Date(d).toISOString().slice(0, 19).replace("T", " ") + " +0000";
  let e = await envoyer({ "ops.json": await poser("c", [{ name: "Chef", uuid: "5" }]), "banned-players.json": await poser("d", [{ name: "Tricheur", uuid: "6", reason: "Triche", expires: "forever" },
    { name: "Fini", uuid: "7", expires: fin(Date.now() - 60000) }, { name: "Bientot", uuid: "8", expires: fin(Date.now() + 1500) }]) });
  t = [await recent("Hote", "7.0.1.9"), await recent("Chef", "7.0.1.9"), await recent("Tricheur", "7.0.1.1"), await recent("Tricheur2", "7.0.1.1"), await recent("Fini", "7.0.1.2"), await recent("Bientot", "7.0.1.3")];
  verifie("hôte et opérateur jamais venus : pseudos gardés", e.statut === 200 && t[0].raison === "pris" && dit(t[1], "est réservé"), [e, t]);
  // La majuscule d'un joueur d'avant vient du monde ; revenu au bon pseudo, il est de nouveau prévenu.
  coord.s.acces.joueurs.zoe = { pseudo: "zoe", ips: { "7.0.2.1": Date.now() }, par: "déjà venu", quand: 1 };
  delete coord.s.acces.listes["usercache.json"];
  await envoyer({ "ops.json": { h: "c".repeat(64), t: 1 }, "banned-players.json": { h: "d".repeat(64), t: 1 }, "usercache.json": await poser("f", [{ name: "Zoe", uuid: "9" }]) });
  r = [];
  for (const n of ["zoe", "Zoe", "zoe", "zoe"]) r.push((await recent(n, "7.0.2.1")).entre === true);
  verifie("majuscule : prévenu à chaque nouvelle erreur, puis entre", r.join() === "false,true,false,true", r);
  coord.s.acces.applis["7.0.1.1"] = { quand: Date.now(), pseudo: "Malo" };
  r = [await recent("Malo", "7.0.1.1"), await recent("Tricheur3", "7.0.1.1")];
  delete coord.s.acces.applis["7.0.1.1"]; delete coord.s.acces.joueurs.malo.ips["7.0.1.1"];
  verifie("Cloudex ouvert sur la connexion d'un banni : un joueur connu entre, pas un inconnu", r[0].entre === true && r[1].raison === "refuse", r);
  verifie("banni dans la console : lui et sa connexion, avec la raison", dit(t[2], "Raison : Triche") && t[3].raison === "refuse", t);
  await new Promise((ok) => setTimeout(ok, 1600));   // délai : le bannissement dure une seconde et demie
  t = [t[4], t[5], await recent("Bientot", "7.0.1.3")];
  verifie("bannissement fini : entre", t[0].entre === true && t[1].raison === "refuse" && t[2].entre === true, t);
  await envoyer({ "ops.json": { h: "c".repeat(64), t: 1 }, "banned-players.json": await poser("e", []) });
  t = [await recent("Tricheur", "7.0.1.1"), await recent("Tricheur2", "7.0.1.1")];
  verifie("pardon dans la console : il revient", t.every((x) => x.entre === true), t);
  await appel("/liberer", { jeton: h.j.jeton });
}
// Liste pas encore faite (monde illisible) : qui entre est reconnu ensuite, sans rien prendre à un joueur connu. Puis un hôte
// muet : ceux qui entrent sont notés quand même.
{
  const h = await appel("/prendre", { machine: "pc-hote", pseudo: "Hote" }), signaler = (...joueurs) => appel("/signal", { jeton: h.j.jeton, etat: "enligne", joueurs });
  const cle = "petit-bois/mondes/" + coord.s.generation + ".json", monde = objets.get(cle), avant = coord.s.acces;
  coord.s.acces = undefined;
  objets.set(cle, "{");
  t = [await recent("Premier", "7.0.3.1"), await recent("Hote", "7.0.3.2"), await recent("Chef", "7.0.3.2")];
  await signaler("Premier", "Voisin");
  objets.set(cle, monde);
  await signaler("Premier", "Voisin");
  r = [await recent("Premier", "7.0.3.1"), await recent("Premier", "7.0.3.9"), await recent("Hote", "7.0.3.2"), await recent("Chef", "7.0.3.2"), await recent("Voisin", "7.0.3.4")];
  verifie("liste pas encore faite : on entre, et on revient ensuite de la même connexion", t.every((x) => x.entre && x.provisoire) && r[0].entre === true && !r[0].provisoire && r[1].raison === "pris", [t, r]);
  verifie("... l'hôte, un opérateur du monde et un joueur de son réseau restent gardés", r.slice(2).every((x) => x.raison === "pris"), r);
  coord.s.acces = avant;
  avant.joueurs.assidu = { pseudo: "Assidu", ips: { "7.0.4.1": 5 }, par: null, quand: 5 };
  await recent("Assidu", "7.0.4.1", true); await recent("Assidu", "7.0.4.2", true);
  verifie("compte vérifié : la date de sa connexion suit, sans en noter une autre", Object.keys(avant.joueurs.assidu.ips).join() === "7.0.4.1" && avant.joueurs.assidu.ips["7.0.4.1"] > 5, avant.joueurs.assidu);
  await admin("/admin/droits", { id: "petit-bois", qui: "tous", droits: { joueurs: false } });
  coord.s.verrou.signal -= 4 * 60000;
  t = [await recent("PendantPanne", "7.0.4.3")];
  await signaler("PendantPanne");
  t.push(await recent("PendantPanne", "7.0.4.3"));
  verifie("entré pendant une panne : il revient", t.every((x) => x.entre === true), t);
  await admin("/admin/droits", { id: "petit-bois", qui: "tous", droits: { joueurs: true } });
  await appel("/liberer", { jeton: h.j.jeton });
}
// Palworld : l'essai TCP fait foi pour le port UDP ; pas de SRV.
ecoutes.set("82.66.1.9:19205", mot);
let q = await depuis("82.66.1.9", "/prendre", { machine: "pc-pal", pseudo: "Ami" }, codePal);
const jp = q.j.jeton;
await depuis("82.66.1.6", "/direct/essai", { port: 19205, mot }, codePal);
q = await depuis("82.66.1.6", "/direct", { jeton: jp, port: 19205, udp: true }, codePal);
verifie("Palworld, essai raté : visé, mais dit injoignable", q.j.direct && q.j.joignable === false && de("monde-pal.exemple.fr")[0].content === "82.66.1.6", q.j);
await depuis("82.66.1.9", "/direct/essai", { port: 19205, mot }, codePal);
q = await depuis("82.66.1.9", "/direct", { jeton: jp, port: 19205, udp: true }, codePal);
verifie("Palworld après l'essai : joignable", q.j.joignable === true && de("monde-pal.exemple.fr")[0].content === "82.66.1.9" && !de("_minecraft._tcp.monde-pal.exemple.fr").length, [q.j, entrees]);
instances.get("monde-pal").s.essai.quand -= 62 * 60 * 1000;
q = await depuis("82.66.1.10", "/direct", { jeton: jp, port: 19205, udp: true }, codePal);
verifie("Palworld, une heure plus tard et nouvelle IP de la box : toujours joignable", q.j.joignable === true && de("monde-pal.exemple.fr")[0].content === "82.66.1.10", q.j);
await depuis("82.66.1.10", "/liberer", { jeton: jp }, codePal);
r = await depuis("82.66.1.10", "/prendre", { machine: "pc-pal", pseudo: "Ami" }, codePal);
// Code changé en pleine partie : le mot de passe du jeu change au lancement suivant, partout à la fois.
const motPal = async (c) => [(await demander("/serveur", null, { "x-code": c })).j.palworld.motDePasse, (await demander("/site/adresses", { id: "monde-pal", code: c }, { "x-site-cle": "cle-site" })).j.motDePasse];
await admin("/admin/serveur", { id: "monde-pal", palworld: { motDePasse: "mot-du-debut" } });
let change = (await admin("/admin/serveur", { id: "monde-pal", nouveauCode: true })).j;
codePal["x-code"] = change.code;
t = await motPal(change.code);
verifie("Palworld, code changé en pleine partie : celui du jeu en cours reste montré", change.palworld.motDePasse !== "mot-du-debut" && t.every((m) => m === "mot-du-debut"), [change, t]);
q = await depuis("82.66.1.10", "/direct", { jeton: r.j.jeton, port: 19205 }, codePal);
verifie("Palworld sans « udp » : refusé", q.j.direct === false && q.j.raison === "port", q.j);
q = await depuis("82.66.1.10", "/direct", { jeton: r.j.jeton, port: 19202, udp: true }, codePal);
verifie("Palworld, port d'un autre emplacement : refusé", q.j.direct === false && q.j.raison === "port", q.j);
await depuis("82.66.1.10", "/liberer", { jeton: r.j.jeton }, codePal);
t = await motPal(change.code);
verifie("... et le nouveau ensuite", t.every((m) => m === change.palworld.motDePasse), t);
// Ce que /direct refuse, et ce que voient les autres.
p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "192.168.1.20" });
verifie("IP privée : pas de direct", r.j.direct === false && r.j.raison === "ip" && garee(), r.j);
r = await appel("/direct", { jeton: "faux", port: 25602, ip: "82.66.1.2" });
verifie("sans le verrou : refusé", r.statut === 409 && garee(), r);
r = await appel("/direct", { jeton: p.j.jeton, port: 25610, ip: "82.66.1.2" });
verifie("autre port que celui de l'emplacement : refusé, rien d'écrit", r.j.direct === false && r.j.raison === "port" && garee(), [r.j, entrees]);
await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2" });
r = await appel("/direct/cible");
verifie("/direct/cible fermée de l'extérieur", r.statut === 404 && !JSON.stringify(r.j).includes("82.66.1.2"), r);
r = [await appel("/ia", { quoi: "etat" }), await appel("/ia/lien")];
verifie("/ia fermée de l'extérieur, /ia/lien seulement en WebSocket", r[0].statut === 404 && r[1].statut === 426, r);
r = await sansCode("/public/serveur?id=petit-bois");
verifie("/public/serveur sans l'IP de l'hôte", r.statut === 200 && !JSON.stringify(r.j).includes("82.66.1.2"), r);
r = await admin("/admin/dns", { id: "petit-bois" });
verifie("/admin/dns garde la box de l'hôte", r.j.ok && de(NOM)[0].content === "82.66.1.2", [r.j, de(NOM)]);
await appel("/liberer", { jeton: p.j.jeton });
r = await appel("/etat");
verifie("arrêt : plus de direct dans /etat", r.j.direct === null && garee(), r.j.direct);

// Permissions : refusées par le Worker lui-même, au compte et non au pseudo ou au PC.
const malo = { ...code, "x-compte": "a".repeat(64) }, lina = { ...code, "x-compte": "b".repeat(64) }, chef = { ...code, "x-compte": "c".repeat(64), "x-admin": "admin-test" };
const place = async (qui, pour, machine = "pc-essai") => { const x = await demander("/prendre", { machine, pseudo: "Malo", pour }, qui); if (x.j.ok) await demander("/liberer", { jeton: x.j.jeton }, qui); return x.j.ok ? "ok" : x.j.refusDroit; };
const places = async (qui) => { const l = []; for (const pour of ["heberger", "reglages", "sauvegardes", "mods", "plugins", "rattrapage"]) l.push(await place(qui, pour)); return l.join(); };
verifie("permissions d'office : tout sauf les mods", await places(malo) === "ok,ok,ok,mods,ok,ok" && await places(code) === "ok,ok,ok,mods,ok,ok", await places(malo));
for (const [qui, pseudo] of [[malo, "Malo"], [lina, "Malo"], [chef, "Chef"]]) await demander("/acces/jeton", { pseudo }, qui);
r = await admin("/admin/droits?id=petit-bois");
verifie("l'admin voit deux comptes du même pseudo, et aucune empreinte", r.j.gens.filter((g) => g.pseudo === "Malo").length === 2 && !/a{64}|b{64}/.test(JSON.stringify(r.j)), r.j);
const compteDe = async (h) => { await demander("/acces/jeton", { pseudo: "Vu" }, h); const g = (await admin("/admin/droits?id=petit-bois")).j.gens.find((x) => x.pseudo === "Vu"); await demander("/acces/jeton", { pseudo: "Malo" }, h); return g.qui; };
const rien = { heberger: false, reglages: false, sauvegardes: false, joueurs: false, console: false };
r = await admin("/admin/droits", { id: "petit-bois", qui: "tous", droits: rien });
await admin("/admin/droits", { id: "petit-bois", qui: await compteDe(lina), droits: { heberger: true, console: true } });
verifie("tout le monde bloqué, Lina héberge", await places(malo) === "heberger,reglages,sauvegardes,mods,ok,ok" && await places(code) === await places(malo) && await places(lina) === "ok,reglages,sauvegardes,mods,ok,ok", [r.j, await places(lina)]);
verifie("sans « joueurs », pas de console", (await demander("/etat", null, lina)).j.droits.console === false);
verifie("l'admin fait tout, et son autre PC sans la clé aussi", await places(chef) === "ok,ok,ok,ok,ok,ok" && await places({ ...code, "x-compte": "c".repeat(64) }) === "ok,ok,ok,ok,ok,ok");
verifie("bannir et Bedrock refusés aussi", (await demander("/acces/decider", { pseudo: "Ami", decision: "retirer" }, malo)).j.refusDroit === "joueurs" && (await demander("/bedrock", { actif: true }, malo)).j.refusDroit === "reglages");
verifie("un joueur ne change pas les permissions, ni ne se dit admin", (await demander("/admin/droits", { id: "petit-bois", qui: "tous", droits: { mods: true } }, malo)).statut === 403 && await place({ ...malo, "x-est-admin": "1" }, "heberger") === "heberger");
p = await demander("/prendre", { machine: "pc-lina", pseudo: "Lina", pour: "heberger" }, lina);
await demander("/signal", { jeton: p.j.jeton, etat: "enligne", reglages: { valeurs: {} } }, lina);
r = await demander("/reglages", { pseudo: "Malo", valeurs: { difficulte: "easy" } }, malo);
verifie("réglages chez l'hôte : refusés à qui n'a pas le droit, pas à l'admin", r.j.raison === "droit" && (await demander("/reglages", { pseudo: "Chef", valeurs: { difficulte: "easy" } }, chef)).j.raison !== "droit", r.j);
await demander("/passer", { jeton: p.j.jeton, actif: true }, lina);
r = await demander("/candidater", { machine: "pc-malo", pseudo: "Malo" }, malo);
verifie("prendre la main demande « héberger »", r.j.ok === false && r.j.raison === "droit", r.j);
await admin("/admin/droits", { id: "petit-bois", qui: await compteDe(lina), droits: { heberger: false } });
r = await demander("/signal", { jeton: p.j.jeton, etat: "enligne" }, lina);
t = await demander("/prendre", { machine: "pc-lina", pseudo: "Lina", ancien: p.j.jeton, pour: "heberger" }, lina);
verifie("retiré pendant qu'il héberge : pas coupé, mais sa place ne se reprend pas après un plantage", r.j.ok && t.j.refusDroit === "heberger", [r.j, t.j]);
coord.s.verrou.signal -= 4 * 60000;
r = await demander("/signal", { jeton: p.j.jeton, etat: "enligne" }, lina);
verifie("... ni par une panne de 4 min", r.j.ok && !r.j.perdu, r.j);
coord.s.verrou.signal -= 61 * 60000;
r = await demander("/signal", { jeton: p.j.jeton, etat: "enligne" }, lina);
t = await demander("/prendre", { machine: "pc-lina", pseudo: "Lina", pour: "rattrapage", coupureConnue: true }, lina);
verifie("... ni après une heure de silence ; il peut encore envoyer sa partie", r.j.perdu && !r.j.hebergeur && r.j.coupure.pseudo === "Lina" && t.j.ok, [r.j, t.j]);
await demander("/liberer", { jeton: t.j.jeton, ajour: true }, lina);
await admin("/admin/droits", { id: "petit-bois", qui: await compteDe(lina), droits: { heberger: true } });
p = await demander("/prendre", { machine: "pc-lina", pseudo: "Lina" }, lina);
await demander("/signal", { jeton: p.j.jeton, etat: "enligne" }, lina);
coord.s.verrou.signal -= 4 * 60000;
r = await demander("/signal", { jeton: p.j.jeton, etat: "enligne" }, lina);
p = await demander("/prendre", { machine: "pc-lina", pseudo: "Lina", ancien: p.j.jeton }, lina);
verifie("avec la permission, sa place lui revient dans les deux cas", r.j.ok && p.j.ok, [r.j, p.j]);
const ancienPc = { ...code, "x-compte": "c".repeat(64) }, quiChef = await compteDe(ancienPc);
const sesMods = async () => (await demander("/etat", null, ancienPc)).j.droits.mods;
t = [await sesMods()];
env.ADMIN = "admin-neuf";
t.push(await sesMods());
env.ADMIN = "admin-test";
verifie("clé d'admin remplacée : le compte vu avec l'ancienne n'est plus admin", t.join() === "true,false", t);
await admin("/admin/droits", { id: "petit-bois", qui: quiChef, admin: false });
{
  const neuve = { ...code, "x-compte": "d".repeat(64), "x-compte-avant": "b".repeat(64) }, heberge = async (h) => (await demander("/etat", null, h)).j.droits.heberger;
  t = [await heberge(neuve), await heberge(lina), await heberge({ ...code, "x-compte": "e".repeat(64), "x-compte-avant": "b".repeat(64) })];
  verifie("phrase de compte changée : la permission de Lina suit la nouvelle, l'ancienne n'en a plus rien", t.join() === "true,false,false", t);
  Object.assign(lina, neuve);
}
verifie("l'admin retiré redevient tout le monde", await place(ancienPc, "mods") === "mods");
r = await demander("/prendre", { machine: "pc-malo", pseudo: "Malo" }, malo);
verifie("une appli d'avant les permissions reçoit un refus lisible", !r.j.ok && !!r.j.reserve && !!r.j.reserve.pseudo, r.j);
// Un entretien n'ouvre pas le serveur à qui ne peut pas héberger, mais se finit toujours.
await demander("/liberer", { jeton: p.j.jeton }, lina);
p = await demander("/prendre", { machine: "pc-malo", pseudo: "Malo", pour: "rattrapage" }, malo);
const signaler = async (etat) => (await demander("/signal", { jeton: p.j.jeton, etat }, malo)).j;
r = [p.j.ok, (await signaler("preparation")).ok, (await signaler("enligne")).refusDroit, (await demander("/direct", { jeton: p.j.jeton, port: 25565 }, malo)).j.refusDroit,
  (await demander("/prendre", { machine: "pc-malo", pseudo: "Malo", pour: "heberger", ancien: p.j.jeton }, malo)).j.refusDroit, (await signaler("envoi")).ok, (await demander("/liberer", { jeton: p.j.jeton }, malo)).j.ok];
verifie("place prise pour un entretien : elle ne sert pas à héberger", r.join() === "true,true,heberger,heberger,heberger,true,true", r);
await demander("/prendre", { machine: "pc-chef", pseudo: "Chef" }, chef);
r = await sansCode("/public/serveur?id=petit-bois");
verifie("la page publique ne dit rien des permissions", !/droits/.test(JSON.stringify(r.j)), r.j);

// Changement de code : l'ancienne clé partagée et les connexions des applis valaient pour l'ancien.
env.CLE = "cle-partagee";
const vieille = { "x-cle": "cle-partagee", "x-salon": "test" };
await admin("/admin/serveur", { id: "test", nom: "Essai" });
const connue = async (ip) => (await (await env.COORD.get("petit-bois").fetch(new Request("https://coordinateur/acces/reconnu", { method: "POST", headers: { "x-salon": "petit-bois" }, body: JSON.stringify({ ip }) }))).json()).reconnu;
await depuis("5.6.8.1", "/acces/jeton", { pseudo: "Copain" });
t = await entrer("Copain", { ip: "5.6.8.1" });
verifie("avant : l'ancienne clé sert, l'appli et le joueur sont reconnus", (await demander("/etat", null, vieille)).statut === 200 && await connue("5.6.8.1") && t.entre === true, t);
verifie("oublier les connexions : jamais depuis l'extérieur", (await demander("/admin/oublier", {}, code)).statut === 403 && (await admin("/admin/oublier", {})).statut === 404 && await connue("5.6.8.1"));
await admin("/admin/serveur", { id: "test", nom: "Essai bis" });
verifie("serveur modifié sans changer son code : l'ancienne clé sert toujours", (await demander("/migration", null, vieille)).statut === 200);
await depuis("5.6.8.2", "/acces/jeton", { pseudo: "Parti" });
await entrer("Parti", { ip: "5.6.8.2" });
await entrer("Seul", { ip: "5.6.8.3" });
for (const decision of ["bannir", "debannir"]) await appel("/acces/decider", { pseudo: "Seul", decision, par: "Kenzo92" });
verifie("entré tout seul, banni puis débanni : toujours pas reconnu", await connue("5.6.8.2") && !(await connue("5.6.8.3")));
await appel("/acces/decider", { pseudo: "Parti", decision: "bannir" });
await admin("/admin/serveur", { id: "test", nouveauCode: true });
r = await admin("/admin/serveur", { id: "petit-bois", nouveauCode: true });
const neuf = { "x-code": r.j.code };
await depuis("5.6.8.9", "/acces/decider", { pseudo: "Parti", decision: "debannir", par: "Kenzo92" }, neuf);
verifie("banni avant le changement de code, débanni après : pas reconnu non plus", !(await connue("5.6.8.2")));
verifie("code changé", r.statut === 200 && r.j.code !== "CODEPAL99" && !r.j.connexionsGardees, r.j);
verifie("l'ancienne clé ne sert plus un serveur dont le code a changé", (await demander("/migration", null, vieille)).statut === 401 && (await demander("/etat", null, vieille)).statut === 401);
verifie("elle lit toujours l'appli, pour la mise à jour", (await demander("/appli", null, { ...vieille, "x-salon": "appli" })).statut === 200);
verifie("la connexion de l'appli n'est plus reconnue", !(await connue("5.6.8.1")));
t = (await demander("/direct/entree", { pseudo: "Copain", ip: "5.6.8.1", nom: NOM }, neuf)).j;
verifie("le joueur entre toujours depuis sa connexion", t.entre === true, t);
for (const decision of ["bannir", "debannir"]) await depuis("5.6.8.9", "/acces/decider", { pseudo: "Copain", decision }, neuf);
verifie("y jouer, ou être banni puis débanni, ne la fait pas reconnaître de nouveau", !(await connue("5.6.8.1")));
const vrai = Date.now;
Date.now = () => vrai() + 5 * 60000;
await depuis("5.6.8.1", "/acces/jeton", { pseudo: "Copain" }, neuf);
verifie("l'appli qui a le nouveau code l'est de nouveau", await connue("5.6.8.1"));
Date.now = vrai;

// Les routes du Worker, lues dans son source : une nouvelle est donc essayée d'office, sans clé, puis par un membre sans aucune
// permission pendant qu'un autre héberge et passe la main. Il est refusé, sauf ici : lire, dire qui il est, ou ce que l'appli et
// le plugin envoient sans tenir la place.
const POUR_TOUS = new Set(("/serveur /etat /droits /pack /personnages /mondes /monde/manques /tuiles/preparer /reperes /inventaire /renoncer "
  + "/dns /direct/entree /direct/essai /acces/reconnu /acces/cestmoi /acces/mien /acces/jeton /acces/demande").split(" "));
await admin("/admin/droits", { id: "petit-bois", qui: "tous", droits: { ...rien, mods: false } });
p = await demander("/prendre", { machine: "pc-hote", pseudo: "Hote" }, { ...neuf, "x-admin": env.ADMIN });
await demander("/signal", { jeton: p.j.jeton, etat: "enligne", joueurs: [] }, neuf);
const passe = await demander("/passer", { jeton: p.j.jeton, actif: true }, neuf);
env.CLE_SITE = "cle-du-site";
const exemple = { machine: "pc-malo", pseudo: "Copain", id: "petit-bois", qui: "tous", ip: "5.6.7.8", nom: "x", valeurs: { difficulte: "easy" }, fichiers: {}, base: 3 };
const routes = [...new Set([...readFileSync(cheminWorker, "utf8").matchAll(/(?:url\.pathname === |case )"(\/[a-z][a-z/-]*)"/g)].map((m) => m[1]))].filter((c) => !c.startsWith("/public/"));
const essayer = async (cle, corps) => { const l = []; for (const c of routes) l.push([c, await demander(c, corps, cle)]); return l; };
const libres = [...await essayer({}), ...await essayer({}, exemple)].filter(([, x]) => x.statut < 400).map(([c]) => c);
verifie("aucune route ne répond sans clé (" + routes.length + " essayées)", passe.j.ok && routes.length > 40 && !libres.length, libres);
// Refusé pour de bon : la clé, la permission ou le jeton de la place. Un autre refus (rien à faire maintenant…) ne prouve rien.
const refuse = ({ statut, j }) => [401, 403, 426].includes(statut) || (statut === 404 && j.erreur === "route") || (statut === 409 && !!(j.refusDroit || j.raison === "droit" || j.perdu));
const sansDroit = { ...neuf, "x-compte": "e".repeat(64) }, reserves = (await essayer(sansDroit)).filter(([c, x]) => x.statut < 400 && /^\/(admin|site|compte)\//.test(c)).map(([c]) => c);
const ouvertes = (await essayer(sansDroit, exemple)).filter(([c, x]) => !POUR_TOUS.has(c) && !refuse(x)).map(([c, x]) => [c, x.statut, x.j.raison || x.j.erreur]);
verifie("... ni à un membre sans permission : exige-en une (droits), la clé d'admin ou le jeton de la place avant toute autre réponse, sinon range-la dans POUR_TOUS", !reserves.length && !ouvertes.length, [reserves, ouvertes]);
r = await demander("/dns", { bedrock: "voleur.wdn.gg", console: "Voleur" }, sansDroit);
verifie("... et l'adresse Bedrock ne se note que de qui peut héberger", r.statut === 200 && r.j.bedrockNote === false && r.j.consoleNote === false, r.j);

// Des robots prennent toutes les places et toute la liste : un habitué et un nouveau entrent quand même.
{
  const venir = async (pseudo, ip) => (await demander("/direct/entree", { pseudo, ip, nom: NOM, verifie: false }, neuf)).j;
  const premier = await venir("Fidele", "9.0.0.1"), bande = async () => { const l = []; for (let i = 0; i < 8; i++) l.push(await venir("Bande" + i, "9.0.3.1")); return l; };
  await bande();
  Date.now = () => vrai() + 25 * 3600000;
  const lendemain = await venir("Fidele", "9.0.0.1");
  verifie("revenu un autre jour : le serveur de jeu sait que c'est un habitué", premier.entre && !premier.habitue && lendemain.habitue === true, [premier, lendemain]);
  t = await bande();
  verifie("huit pseudos d'une même connexion, revenus le lendemain : pas des habitués", t.every((x) => x.entre && !x.habitue), t);
  await venir("DuJour", "9.0.1.1");
  let robots = 0, privilegies = 0;
  const flot = async () => { for (let i = 0; i < 160; i++) for (const p of ["a", "b"]) { const q = () => venir("Bot" + i + p, "2001:db8:" + (i >> 4) + ":" + i + "::1"); let x = await q(); if (x.raison === "nouveau") x = await q(); if (x.entre) robots++; if (x.habitue) privilegies++; } };
  await flot();
  t = [await venir("ToutNeuf", "9.0.0.2"), await venir("Fidele", "9.0.0.1"), await venir("DuJour", "9.0.2.1")];
  verifie("liste remplie de robots : un nouveau entre, l'habitué est resté", robots > 300 && t[0].entre === true && t[1].habitue === true, [robots, t]);
  verifie("... et le pseudo d'un joueur venu aujourd'hui n'est pas libéré", t[2].raison === "pris", t[2]);
  Date.now = () => vrai() + 51 * 3600000;
  await flot();
  t = await venir("EncoreNeuf", "9.0.0.3");
  verifie("des robots revenus le lendemain ne sont pas des habitués, et un nouveau entre", !privilegies && t.entre === true, [privilegies, t]);
  for (let i = 0; i < 320; i++) await venir("Seul" + i, "2001:dba:" + i + "::1");
  t = await venir("EncoreNeuf", "9.0.2.1");
  verifie("un robot par réseau : le pseudo d'un joueur du jour n'est toujours pas libéré", t.raison === "pris", t);
  Date.now = vrai;
}

api.close();
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
