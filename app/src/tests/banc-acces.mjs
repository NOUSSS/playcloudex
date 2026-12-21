if (!crypto.subtle.timingSafeEqual) crypto.subtle.timingSafeEqual = (a, b) => { const x = new Uint8Array(a.buffer ? a.buffer.slice(a.byteOffset, a.byteOffset + a.byteLength) : a), y = new Uint8Array(b.buffer ? b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength) : b); if (x.length !== y.length) throw new TypeError("longueurs"); let d = 0; for (let i = 0; i < x.length; i++) d |= x[i] ^ y[i]; return d === 0; };
// Banc « qui peut entrer » : Worker survie-gifi en mémoire derrière un petit serveur HTTP, vrai
// aiguilleur, faux Paper sur 127.0.0.1:35602, clients Minecraft factices.
import http from "node:http";
import net from "node:net";
import { spawn } from "node:child_process";
const [, , cheminWorker, cheminAiguilleur] = process.argv;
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
  instances.set(id, new Coordinateur({ storage: { get: async k => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); }, setAlarm: async () => {} } }, env)); }
  const o = instances.get(id); return { fetch: (r) => o.fetch(r) }; } };
// Registre : petit-bois sur e2 (25602), monde avec usercache (Ami, Copain, .Xboxeur, Intrus banni).
objets.set("registre/serveurs.json", JSON.stringify({
  serveurs: { "petit-bois": { nom: "Petit Bois", code: "CODEPAL99", relais: "e2", dns: "petit-bois.exemple.fr" },
    "monde-pal": { nom: "Monde Pal", code: "CODEPALW77", jeu: "palworld", relais: "e5", dns: "monde-pal.exemple.fr" } },
  relais: { hote: "203.0.113.10", dns: "relais.exemple.fr", port: 2333, cle: "x", emplacements: {
    e2: { jeton: "0".repeat(32), java: 25602, bedrock: 19202 }, e5: { jeton: "1".repeat(32), java: 25605, bedrock: 19205 } } },
}));
const h1 = "a".repeat(64), h2 = "b".repeat(64);
objets.set("petit-bois/objets/" + h1, await gz([{ name: "Ami", uuid: "1" }, { name: "Copain", uuid: "2" }, { name: ".Xboxeur", uuid: "3" }, { name: "Intrus", uuid: "4" }]));
objets.set("petit-bois/objets/" + h2, await gz([{ name: "Intrus", uuid: "4" }]));
objets.set("petit-bois/mondes/3.json", JSON.stringify({ fichiers: { "usercache.json": { h: h1 }, "banned-players.json": { h: h2 } } }));
// génération 3 : on la pose dans le Coordinateur
env.COORD.get("petit-bois");
await instances.get("petit-bois").charger(); instances.get("petit-bois").s.generation = 3;

let ipVue = "203.0.113.10";
const srv = http.createServer(async (req, res) => {
  const morceaux = []; for await (const m of req) morceaux.push(m);
  const h = new Headers(); for (const [k, v] of Object.entries(req.headers)) h.set(k, v);
  h.set("cf-connecting-ip", ipVue);
  const r = await W.fetch(new Request("https://banc" + req.url, { method: req.method, headers: h, body: req.method === "POST" ? Buffer.concat(morceaux) : undefined }), env, {});
  res.writeHead(r.status, { "content-type": "application/json" }); res.end(Buffer.from(await r.arrayBuffer()));
}).listen(8787);
// faux Paper : répond « BIENVENUE » à toute connexion (paperMuet : referme sans rien dire, comme
// rathole sans PC relié)
let paperMuet = false;
net.createServer(c => c.once("data", () => paperMuet ? c.destroy() : c.end("BIENVENUE"))).listen(35602, "127.0.0.1");
const aig = spawn("node", [cheminAiguilleur], { env: { ...process.env, CLOUDEX_WORKER: "http://127.0.0.1:8787", CLOUDEX_DOMAINE: "exemple.fr" }, stdio: ["ignore", "pipe", "pipe"] });
let journalAig = ""; aig.stdout.on("data", d => journalAig += d); aig.stderr.on("data", d => journalAig += d);
await new Promise(r => setTimeout(r, 800));

const varInt = (n) => { const o = []; do { let b = n & 0x7f; n >>>= 7; if (n) b |= 0x80; o.push(b); } while (n); return Buffer.from(o); };
const ch = (t) => { const b = Buffer.from(t); return Buffer.concat([varInt(b.length), b]); };
const pq = (id, ...m) => { const c = Buffer.concat([varInt(id), ...m]); return Buffer.concat([varInt(c.length), c]); };
function connecter(pseudo, { nom = "petit-bois.exemple.fr", port = 25602, suivant = 2, ip = "127.0.0.1", depuis, statut } = {}) {
  return new Promise((ok) => {
    const s = net.connect({ host: ip, port, ...(depuis ? { localAddress: depuis } : {}) });
    let tout = Buffer.alloc(0);
    s.on("data", d => tout = Buffer.concat([tout, d]));
    s.on("close", () => ok(tout.toString("utf8")));
    s.on("error", () => ok("ERREUR"));
    const hs = pq(0, varInt(774), ch(nom), Buffer.from([port >> 8, port & 255]), varInt(suivant));
    s.write(suivant === 1 ? (statut ? Buffer.concat([hs, pq(0)]) : hs) : Buffer.concat([hs, pq(0, ch(pseudo), Buffer.alloc(16))]));
    setTimeout(() => s.end(), 3000);
  });
}
const code = { "x-code": "CODEPAL99" };
const appel = async (chemin, corps) => { const r = await W.fetch(new Request("https://banc" + chemin, { method: corps ? "POST" : "GET", headers: { ...code, "content-type": "application/json" }, body: corps ? JSON.stringify(corps) : undefined }), env, {}); return { statut: r.status, j: await r.json() }; };
let ok = 0, ko = 0;
const verifie = (n, c, d) => { if (c) { ok++; console.log("OK   ", n); } else { ko++; console.log("ECHEC", n, String(JSON.stringify(d)).slice(0, 400)); } };

try { console.log("amorcer:", await instances.get("petit-bois").amorcerAcces(instances.get("petit-bois").s, "petit-bois")); } catch (e) { console.log("amorcer erreur", e); }
let r = await appel("/etat"); console.log(JSON.stringify(r).slice(0,300));
const noms = (r.j.acces && r.j.acces.joueurs || []).map(j => j.pseudo).sort();
verifie("liste amorcée sans le banni", JSON.stringify(noms) === JSON.stringify([".Xboxeur", "Ami", "Copain"]), r.j.acces);
verifie("banni dans les refusés", r.j.acces.refuses.some(x => x.pseudo === "intrus"), r.j.acces);
let t = await connecter("Inconnu");
verifie("pseudo jamais vu : entre tout seul", t === "BIENVENUE", t);
r = await appel("/etat");
verifie("aucune demande dans l'appli, il est sur la liste", r.j.acces.demandes.length === 0 && r.j.acces.joueurs.some(j => j.pseudo === "Inconnu"), r.j.acces);
verifie("pas d'IP dans /etat", !JSON.stringify(r.j).includes("127.0.0.1"), r.j.acces);
t = await connecter("Inconnu", { depuis: "127.0.0.9" });
verifie("son pseudo pris depuis une autre IP : refusé", t.includes("déjà pris"), t);
t = await connecter("Ami");
verifie("pseudo d'un ami connu depuis une IP inconnue : refusé", t.includes("déjà pris sur Petit Bois"), t);
r = await appel("/etat");
verifie("toujours aucune demande", r.j.acces.demandes.length === 0, r.j.acces.demandes);
r = await appel("/acces/decider", { pseudo: "Ami", decision: "accepter", par: "Kenzo92" });
verifie("accepter (liste des refusés) marche encore", r.statut === 200, r.j);
// L'ami arrive depuis la connexion où son appli Cloudex s'est signalée : il entre.
r = await appel("/acces/jeton", { pseudo: "Ami" });
await connecter("", { nom: "cloudex-ici." + r.j.jeton, suivant: 1 });
t = await connecter("Ami");
verifie("ami connu, appli vue sur cette connexion : passe au serveur", t === "BIENVENUE", t);
t = await connecter("Ami", { nom: "petit-bois.exemple.fr", port: 25565 });
verifie("par le port 25565 aussi (SRV réel)", t === "BIENVENUE" || t === "", t);
t = await connecter("Intrus", { depuis: "127.0.0.8" });
verifie("banni : refusé", t.includes("Tu ne peux pas rejoindre"), t);
// Appli : jeton puis poignée de main « cloudex-ici »
r = await appel("/acces/jeton", { pseudo: "Copain" });
verifie("jeton de l'appli", r.j.ok && r.j.port === 25602 && r.j.hote === "203.0.113.10", r.j);
t = await connecter("", { nom: "cloudex-ici." + r.j.jeton, suivant: 1 });
verifie("l'appli se signale", t.includes('{"ok":true}'), t);
t = await connecter("", { nom: "cloudex-ici." + r.j.jeton, suivant: 1 });
verifie("jeton à usage unique", t.includes('{"ok":false}'), t);
t = await connecter("NouveauPote");
verifie("appli vue sur cette connexion : un nouveau pseudo entre", t === "BIENVENUE", t);
// Sonde UDP de la connexion directe : paquets vers l'IP de qui demande, port UDP d'emplacement seulement.
{
  const dgram = await import("node:dgram");
  const ecoute = dgram.createSocket("udp4");
  const recus = [];
  ecoute.on("message", m => recus.push(m.toString()));
  await new Promise(ok => ecoute.bind(19202, "127.0.0.1", ok));
  const nonce = "0123456789abcdef0123456789abcdef";
  t = await connecter("", { nom: "cloudex-sonde.19202." + nonce, suivant: 1 });
  await new Promise(ok => setTimeout(ok, 1200));
  verifie("sonde UDP : envoyée à qui demande", t.includes('{"ok":true}') && recus.length === 3 && recus[0] === "cloudex-sonde " + nonce, [t, recus]);
  t = await connecter("", { nom: "cloudex-sonde.25000." + nonce, suivant: 1 });
  verifie("sonde UDP : port hors des emplacements refusé", t.includes('{"ok":false}'), t);
  for (let i = 0; i < 5; i++) await connecter("", { nom: "cloudex-sonde.19202." + nonce, suivant: 1 });
  t = await connecter("", { nom: "cloudex-sonde.19202." + nonce, suivant: 1 });
  verifie("sonde UDP : 6 par minute au plus", t.includes('{"ok":false}'), t);
  ecoute.close();
}
r = await appel("/etat");
verifie("et il est ajouté à la liste (par appli)", r.j.acces.joueurs.some(j => j.pseudo === "NouveauPote" && j.appli), r.j.acces.joueurs);
// Refus
r = await appel("/acces/decider", { pseudo: "NouveauPote", decision: "retirer" });
verifie("retirer : il passe dans les refusés", !r.j.acces.joueurs.some(j => j.pseudo === "NouveauPote") && r.j.acces.refuses.some(j => j.pseudo === "NouveauPote"), r.j.acces);
t = await connecter("Geneur", { depuis: "127.0.0.6" });
r = await appel("/acces/decider", { pseudo: "Geneur", decision: "retirer", par: "Kenzo92" });
t = await connecter("Geneur", { depuis: "127.0.0.6" });
verifie("joueur retiré : ne rentre plus tout seul", t.includes("Tu ne peux pas rejoindre"), t);
t = await connecter("AutrePseudo", { depuis: "127.0.0.6" });
verifie("ni sous un autre pseudo depuis sa connexion", t.includes("Tu ne peux pas rejoindre"), t);
r = await appel("/acces/decider", { pseudo: "Geneur", decision: "accepter", par: "Kenzo92" });
t = await connecter("Geneur", { depuis: "127.0.0.6" });
verifie("repris : rentre depuis sa connexion", t === "BIENVENUE", t);
for (const p of ["Flot1", "Flot2", "Flot3"]) await connecter(p, { depuis: "127.0.0.7" });
t = await connecter("Flot4", { depuis: "127.0.0.7" });
verifie("4e nouveau pseudo de la même IP dans la journée : refusé", t.includes("Trop de nouveaux joueurs"), t);
// Bedrock par l'appli qui héberge
r = await appel("/acces/demande", { pseudo: ".Inconnu360" });
verifie("Bedrock jamais vu : noté tout seul", r.j.accepte === true && r.j.acces.joueurs.some(j => j.pseudo === ".Inconnu360") && r.j.acces.demandes.length === 0, r.j);
r = await appel("/acces/demande", { pseudo: ".Xboxeur" });
verifie("Bedrock déjà accepté", r.j.accepte === true, r.j);
r = await appel("/acces/decider", { pseudo: ".Inconnu360", decision: "refuser", par: "Kenzo92" });
verifie("refuser Bedrock", r.j.acces.refuses.some(x => x.pseudo === ".Inconnu360"), r.j.acces);
r = await appel("/acces/demande", { pseudo: ".Inconnu360" });
verifie("Bedrock refusé : reste dehors", r.j.refuse === true && r.j.accepte !== true, r.j);
// Robots : IP nue, ou balayage de plusieurs ports
t = await connecter("Robot", { nom: "203.0.113.10", depuis: "127.0.0.2" });
verifie("IP nue : refusé, invité à taper l'adresse", t.includes("adresse du serveur"), t);
r = await appel("/etat");
verifie("IP nue : robot pas noté", !r.j.acces.joueurs.some(d => d.pseudo === "Robot"), r.j.acces.joueurs);
t = await connecter("Ami", { nom: "203.0.113.10" });
verifie("IP nue : un ami connu passe quand même", t === "BIENVENUE", t);
t = await connecter("Scan", { port: 25601, depuis: "127.0.0.3" });
verifie("emplacement vide : aucun serveur", t.includes("Aucun serveur ici"), t);
await connecter("Scan", { port: 25603, depuis: "127.0.0.3" });
t = await connecter("Scan", { depuis: "127.0.0.3" });
r = await appel("/etat");
verifie("balayage de 3 ports : refusé, pas noté", !r.j.acces.joueurs.some(d => d.pseudo === "Scan") && t.includes("adresse du serveur"), [t, r.j.acces.joueurs]);
t = await connecter("Humain", { nom: "relais.exemple.fr", depuis: "127.0.0.4" });
verifie("par relais.exemple.fr:port : entre", t === "BIENVENUE", t);
// Pseudos et identifiants qui sont aussi des propriétés de tout objet JavaScript (constructor,
// __proto__) : ils ne doivent ni passer pour connus, ni casser l'état, ni désigner un serveur.
const sansCode = async (chemin, corps) => { try { const x = await W.fetch(new Request("https://banc" + chemin, { method: corps ? "POST" : "GET", headers: { "content-type": "application/json" }, body: corps ? JSON.stringify(corps) : undefined }), env, {}); return { statut: x.status, j: await x.json().catch(() => null) }; } catch (e) { return { statut: 500, j: { exception: String(e && e.name) } }; } };
r = await sansCode("/relais/envie", { port: 25602, pseudo: "constructor" });
verifie("envie « constructor » : pseudo inconnu, rien de gardé", r.statut === 200 && r.j.connu === false && r.j.garde === false, r);
r = await sansCode("/relais/envie", { port: 25602, pseudo: "__proto__" });
verifie("envie « __proto__ » : refusée", r.statut === 400 && r.j.erreur === "pseudo", r);
const sur = async (chemin, corps) => { try { return await appel(chemin, corps); } catch (e) { return { statut: 500, j: { exception: String(e && e.name), acces: { demandes: [], refuses: [] } } }; } };
r = await sur("/acces/demande", { pseudo: ".ApresEnvie" });
verifie("l'état se sauve encore après ces envies", r.statut === 200 && r.j.acces.joueurs.some(d => d.pseudo === ".ApresEnvie"), r);
r = await appel("/etat");
verifie("aucune envie sans pseudo dans /etat", r.j.envies.every(e => typeof e.pseudo === "string"), r.j.envies);
await sur("/acces/decider", { pseudo: ".ApresEnvie", decision: "refuser" });
await sur("/acces/decider", { pseudo: ".ApresEnvie", decision: "retirer" });
r = await sur("/acces/demande", { pseudo: "constructor" });
verifie("demande « constructor » : noté avec son pseudo, sans casser l'état", r.statut === 200 && r.j.accepte === true && r.j.acces.joueurs.some(d => d.pseudo === "constructor"), r.j);
r = await sur("/acces/decider", { pseudo: "constructor", decision: "refuser", par: "Kenzo92" });
verifie("refuser « constructor » : rangé avec son pseudo", r.statut === 200 && r.j.acces.refuses.some(x => x.pseudo === "constructor"), r.j && r.j.acces);
await sur("/acces/decider", { pseudo: "constructor", decision: "retirer" });
r = await sansCode("/public/serveur?id=constructor");
verifie("/public/serveur?id=constructor : 404", r.statut === 404, r);
r = await sansCode("/public/tuile?id=petit-bois&dim=constructor&rx=0&rz=0");
verifie("/public/tuile dim=constructor : 400", r.statut === 400, r);
// Bornes de l'aiguilleur : nom trop long sur 25565, connexions d'une même IP, poignée de main
// envoyée au compte-gouttes.
{
  const ouvrir = (depuis) => new Promise((pret) => {
    const s = net.connect({ host: "127.0.0.1", port: 25602, localAddress: depuis });
    let ferme = false;
    s.on("close", () => { ferme = true; }); s.on("error", () => {});
    s.on("connect", () => pret({ s, ferme: () => ferme }));
  });
  const pause = (ms) => new Promise((r) => setTimeout(r, ms));
  const long = "a".repeat(64) + ".exemple.fr";
  await connecter("Ami", { nom: long, port: 25565 });
  await pause(200);
  verifie("25565 : nom de plus de 63 caractères refusé sans lecture DNS", /a{40}\S* : hors zone/.test(journalAig), journalAig.slice(-300));
  const tenues = [];
  for (let i = 0; i < 21; i++) tenues.push(await ouvrir("127.0.0.7"));
  await pause(300);
  const coupees = tenues.filter((c) => c.ferme()).length;
  t = await connecter("", { suivant: 1, depuis: "127.0.0.8" });
  verifie("21 connexions d'une même IP : seule la 21e est coupée", coupees === 1 && tenues[20].ferme(), coupees);
  verifie("pendant ce temps, une autre IP passe", t === "BIENVENUE", t);
  for (const c of tenues) c.s.destroy();
  await pause(200);
  const goutte = await ouvrir("127.0.0.9");
  const hs = pq(0, varInt(774), ch("petit-bois.exemple.fr"), Buffer.from([25602 >> 8, 25602 & 255]), varInt(2));
  const debut = Date.now();
  for (let i = 0; i < hs.length - 1 && !goutte.ferme() && Date.now() - debut < 14000; i++) { goutte.s.write(hs.subarray(i, i + 1)); await pause(2000); }
  verifie("poignée de main au compte-gouttes : coupée avant 14 s", goutte.ferme() && Date.now() - debut < 14000, Date.now() - debut);
  goutte.s.destroy();
}
// Connexion directe : faux DNS de Cloudflare, fausse prise du Worker vers le PC de l'hôte.
{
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
  }).listen(8788);
  env.API_CF = "http://127.0.0.1:8788"; env.CF_DNS = "jeton";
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
  const srvDe = () => entrees.find((e) => e.type === "SRV");
  const aDirect = () => entrees.find((e) => e.name === "j-petit-bois.exemple.fr");
  let p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
  const jeton = p.j.jeton;
  r = await appel("/dns", {});
  verifie("avant : SRV vers le relais", r.j.ok && srvDe() && srvDe().data.target === "relais.exemple.fr" && srvDe().data.port === 25602, [r.j, entrees]);
  r = await appel("/direct", { jeton, port: 25602, ip: "192.168.1.20" });
  verifie("IP privée : pas de direct", r.j.direct === false && r.j.raison === "ip", r.j);
  r = await appel("/direct", { jeton, port: 25699, ip: "82.66.1.2" });
  verifie("port fermé chez l'hôte : pas de direct, DNS intact", r.j.direct === false && r.j.raison === "injoignable" && srvDe().data.target === "relais.exemple.fr", r.j);
  r = await appel("/direct", { jeton: "faux", port: 25602, ip: "82.66.1.2" });
  verifie("sans le verrou : refusé", r.statut === 409, r);
  r = await appel("/direct", { jeton, port: 25610, ip: "82.66.1.2" });
  verifie("autre port que celui de l'emplacement : refusé, rien d'écrit", r.j.direct === false && r.j.raison === "port" && !aDirect(), [r.j, entrees]);
  r = await appel("/direct", { jeton, port: 25602, ip: "82.66.1.2" });
  verifie("port joignable : direct", r.j.direct === true, r.j);
  r = await appel("/direct/cible");
  verifie("/direct/cible fermée de l'extérieur", r.statut === 404 && !JSON.stringify(r.j).includes("82.66.1.2"), r);
  verifie("A j-<nom> = IP de l'hôte, TTL 60", aDirect() && aDirect().type === "A" && aDirect().content === "82.66.1.2" && aDirect().ttl === 60 && aDirect().comment.includes("[appli:petit-bois]"), entrees);
  verifie("SRV vers j-<nom>, TTL 60", srvDe().data.target === "j-petit-bois.exemple.fr" && srvDe().data.port === 25602 && srvDe().ttl === 60, srvDe());
  r = await appel("/etat");
  verifie("/etat dit direct, sans l'IP", r.j.direct && !JSON.stringify(r.j).includes("82.66.1.2"), r.j.direct);
  r = await sansCode("/public/serveur?id=petit-bois");
  verifie("/public/serveur sans l'IP de l'hôte", !JSON.stringify(r.j).includes("82.66.1.2"), r.statut);
  // /dns (appelé par l'appli à chaque hébergement) ne remet pas le relais pendant le direct
  const dns = await synchroDnsParRoute();
  verifie("/dns garde le direct", dns.ok && srvDe().data.target === "j-petit-bois.exemple.fr", [dns, srvDe()]);
  r = await appel("/direct/entree", { pseudo: "Ami", ip: "127.0.0.1" });
  verifie("garde du plugin : ami connu à cet endroit entre", r.j.entre === true, r.j);
  r = await appel("/direct/entree", { pseudo: "Etranger", ip: "5.6.7.8", nom: "5.6.7.8:25565" });
  verifie("garde du plugin : robot par l'IP nue de la box, refusé", r.j.entre === false && r.j.raison === "adresse", r.j);
  r = await appel("/direct/entree", { pseudo: "Etranger", ip: "5.6.7.8" });
  verifie("garde du plugin d'avant (sans adresse tapée) : inconnu refusé", r.j.entre === false && r.j.raison === "adresse", r.j);
  r = await appel("/direct/entree", { pseudo: "Etranger", ip: "5.6.7.8", nom: "j-petit-bois.exemple.fr.:25602" });
  verifie("garde du plugin : nouveau pote par l'adresse, entre tout seul", r.j.entre === true, r.j);
  r = await appel("/direct/entree", { pseudo: "Ami", ip: "5.6.7.9", nom: "petit-bois.exemple.fr" });
  verifie("garde du plugin : pseudo d'un ami pris ailleurs, refusé", r.j.entre === false && r.j.raison === "pris", r.j);
  r = await appel("/direct/entree", { pseudo: "__proto__", ip: "5.6.7.8" });
  verifie("garde du plugin : pseudo piégé refusé", r.statut === 400, r);
  r = await appel("/direct", { jeton, port: 25602, ip: "82.66.1.3" });
  verifie("nouvel essai raté (Paper relancé) : le direct d'avant est défait", r.j.direct === false && srvDe().data.target === "relais.exemple.fr" && !aDirect(), [r.j, entrees]);
  r = await appel("/direct", { jeton, port: 25602, ip: "82.66.1.2" });
  verifie("et peut revenir", r.j.direct === true && aDirect(), r.j);
  r = await appel("/liberer", { jeton });
  verifie("arrêt : SRV revenu au relais, A directe effacée", srvDe().data.target === "relais.exemple.fr" && srvDe().data.port === 25602 && !aDirect(), entrees);
  r = await appel("/etat");
  verifie("arrêt : plus de direct dans /etat", r.j.direct === null, r.j.direct);
  // Hôte coupé net (courant) : l'alarme remet le relais quand il se tait.
  p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
  r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2" });
  const coord = instances.get("petit-bois");
  await coord.alarm();
  verifie("hôte vivant : l'alarme garde le direct", srvDe().data.target === "j-petit-bois.exemple.fr", srvDe());
  coord.s.verrou.signal = Date.now() - 2 * 60 * 1000;
  await coord.alarm();
  verifie("hôte muet : l'alarme remet le relais", srvDe().data.target === "relais.exemple.fr" && !aDirect() && coord.s.direct === null, entrees);
  await appel("/liberer", { jeton: p.j.jeton });
  // Port refermé sur la box en plein hébergement : une minute ratée ne suffit pas, deux oui.
  p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
  r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2" });
  ouverts.delete("82.66.1.2:25602");
  await coord.alarm();
  verifie("port refermé, 1re minute : le direct reste", srvDe().data.target === "j-petit-bois.exemple.fr" && coord.s.direct.rates === 1, coord.s.direct);
  await coord.alarm();
  verifie("port refermé, 2e minute : retour au relais", srvDe().data.target === "relais.exemple.fr" && !aDirect() && coord.s.direct === null, entrees);
  ouverts.add("82.66.1.2:25602");
  await appel("/liberer", { jeton: p.j.jeton });
  // Port 25565 de la box ouvert aussi (jeux qui ne lisent pas le SRV, TLauncher) : le nom vise la box,
  // seulement avec Bedrock en NetherNet ; 25565 muet deux minutes : le nom revient au relais.
  {
    const duNom = () => entrees.filter((e) => e.name === "petit-bois.exemple.fr");
    p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", port25565: true });
    verifie("25565 fermé sur la box : direct par le SRV seulement, nom au relais", r.j.direct === true && !r.j.p25565 && duNom()[0].type === "CNAME", [r.j, duNom()]);
    ouverts.add("82.66.1.2:25565");
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", port25565: true });
    verifie("25565 ouvert mais Bedrock par le relais : le nom reste au relais", r.j.p25565 === true && duNom().length === 1 && duNom()[0].type === "CNAME", duNom());
    await appel("/dns", { bedrock: "exemple.wdn.gg" });
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", port25565: true });
    verifie("25565 ouvert, Bedrock en NetherNet : le nom vise la box (A, TTL 60), SRV direct", duNom().length === 1 && duNom()[0].type === "A" && duNom()[0].content === "82.66.1.2" && duNom()[0].ttl === 60 && srvDe().data.target === "j-petit-bois.exemple.fr", [duNom(), srvDe()]);
    ouverts.delete("82.66.1.2:25565");
    await coord.alarm(); await coord.alarm();
    verifie("25565 muet deux minutes : le nom revient au relais, le SRV reste direct", duNom()[0].type === "CNAME" && srvDe().data.target === "j-petit-bois.exemple.fr" && coord.s.direct && !coord.s.direct.p25565, [duNom(), srvDe()]);
    ouverts.add("82.66.1.2:25565");
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", port25565: true });
    await appel("/liberer", { jeton: p.j.jeton });
    verifie("arrêt : nom et SRV revenus au relais", duNom().length === 1 && duNom()[0].type === "CNAME" && srvDe().data.target === "relais.exemple.fr" && !aDirect(), entrees);
    // Geyser au port Bedrock de l'emplacement (21/12/2026) : même nom que Java, plus de Warden ; le nom
    // ne vise la box que si sa signalisation y répond aussi (sinon les joueurs Bedrock seraient perdus).
    const adresses = () => JSON.parse(objets.get("registre/serveurs.json")).serveurs["petit-bois"].adresses;
    p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
    r = await appel("/dns", { bedrockIntegre: true });
    verifie("Bedrock à son port : même nom que Java, port de l'emplacement, plus de Warden",
      r.j.ok && adresses().bedrock === "petit-bois.exemple.fr" && adresses().portBedrock === "19202" && !adresses().nethernet, [r.j, adresses()]);
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", port25565: true, portBedrock: 19202 });
    verifie("port Bedrock fermé sur la box : nom au relais (Bedrock y passe)", r.j.direct === true && r.j.p25565 === true && r.j.bedrock === false && duNom()[0].type === "CNAME", [r.j, duNom()]);
    ouverts.add("82.66.1.2:19202");
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", port25565: true, portBedrock: 19202 });
    verifie("port Bedrock ouvert : le nom vise la box", r.j.bedrock === true && duNom().length === 1 && duNom()[0].type === "A" && duNom()[0].content === "82.66.1.2", [r.j, duNom()]);
    ouverts.delete("82.66.1.2:19202");
    await coord.alarm(); await coord.alarm();
    verifie("port Bedrock muet deux minutes : le nom revient au relais, Java reste direct", duNom()[0].type === "CNAME" && srvDe().data.target === "j-petit-bois.exemple.fr" && coord.s.direct && !coord.s.direct.bedrock && coord.s.direct.p25565, [duNom(), coord.s.direct]);
    await appel("/liberer", { jeton: p.j.jeton });
    await appel("/dns", { bedrock: "autre.wdn.gg" });
    verifie("une appli d'avant renote Warden : son adresse revient", adresses().bedrock === "autre.wdn.gg" && adresses().nethernet === true, adresses());
    ouverts.delete("82.66.1.2:25565");
  }
  // Palworld (UDP) : pas de SRV, le nom lui-même vise la box ; l'appli a fait la sonde du relais.
  {
    const appelPal = async (chemin, corps) => { const x = await W.fetch(new Request("https://banc" + chemin, { method: "POST", headers: { "x-code": "CODEPALW77", "content-type": "application/json" }, body: JSON.stringify(corps) }), env, {}); return { statut: x.status, j: await x.json() }; };
    const duNom = () => entrees.filter((e) => e.name === "monde-pal.exemple.fr");
    let q = await appelPal("/prendre", { machine: "pc-pal", pseudo: "Ami" });
    const jp = q.j.jeton;
    q = await appelPal("/dns", {});
    verifie("Palworld avant : CNAME vers le relais", q.j.ok && duNom().length === 1 && duNom()[0].type === "CNAME", [q.j, duNom()]);
    q = await appelPal("/direct", { jeton: jp, port: 19205, ip: "82.66.1.9" });
    verifie("Palworld sans « udp » : refusé", q.j.direct === false && duNom()[0].type === "CNAME", q.j);
    q = await appelPal("/direct", { jeton: jp, port: 19202, ip: "82.66.1.9", udp: true });
    verifie("Palworld, port d'un autre emplacement : refusé", q.j.direct === false, q.j);
    q = await appelPal("/direct", { jeton: jp, port: 19205, ip: "82.66.1.9", udp: true });
    verifie("Palworld sans sonde du relais : refusé", q.j.direct === false && q.j.raison === "injoignable" && duNom()[0].type === "CNAME", q.j);
    const sonde = async (ip, entetes = { "cf-connecting-ip": "203.0.113.10" }) => { const x = await W.fetch(new Request("https://banc/relais/sonde", { method: "POST", headers: { ...entetes, "content-type": "application/json" }, body: JSON.stringify({ ip, port: 19205 }) }), env, {}); return x.status; };
    verifie("sonde notée seulement venant du relais", await sonde("82.66.1.9", { "cf-connecting-ip": "5.6.7.8" }) === 403, "");
    verifie("sonde notée par le relais", await sonde("82.66.1.8") === 200, "");
    q = await appelPal("/direct", { jeton: jp, port: 19205, ip: "82.66.1.9", udp: true });
    verifie("Palworld : IP différente de celle sondée, refusé", q.j.direct === false && duNom()[0].type === "CNAME", q.j);
    await sonde("82.66.1.9");
    q = await appelPal("/direct", { jeton: jp, port: 19202, ip: "82.66.1.9", udp: true });
    verifie("Palworld sondé, mais port d'un autre emplacement : refusé (port)", q.j.direct === false && q.j.raison === "port", q.j);
    q = await appelPal("/direct", { jeton: jp, port: 19205, ip: "82.66.1.9", udp: true });
    verifie("Palworld en direct : le nom devient une A vers la box, TTL 60, plus de CNAME", q.j.direct === true && duNom().length === 1 && duNom()[0].type === "A" && duNom()[0].content === "82.66.1.9" && duNom()[0].ttl === 60, [q.j, duNom()]);
    q = await appelPal("/dns", {});
    verifie("Palworld : la synchro de l'hébergeur garde le direct", q.j.ok && duNom()[0].type === "A", duNom());
    const cp = instances.get("monde-pal");
    await cp.alarm();
    verifie("Palworld : hôte vivant, l'alarme garde le direct sans test TCP", cp.s.direct && duNom()[0].type === "A", cp.s.direct);
    q = await appelPal("/liberer", { jeton: jp });
    verifie("Palworld arrêté : CNAME du relais revenu, A partie", duNom().length === 1 && duNom()[0].type === "CNAME" && duNom()[0].content === "relais.exemple.fr", duNom());
  }
  async function synchroDnsParRoute() { await new Promise((ok) => setTimeout(ok, 0)); const x = await W.fetch(new Request("https://banc/admin/dns", { method: "POST", headers: { "x-admin": "admin-test", "content-type": "application/json" }, body: JSON.stringify({ id: "petit-bois" }) }), env, {}); return x.json(); }
  // Sans VPS (/admin/reglages sansVps) : chaque hôte reçoit les joueurs chez lui, aucun relais derrière.
  {
    const nom = "petit-bois.exemple.fr", de = (n) => entrees.filter((e) => e.name === n);
    const admin = async (chemin, corps) => { const x = await W.fetch(new Request("https://banc" + chemin, { method: "POST", headers: { "x-admin": "admin-test", "content-type": "application/json" }, body: JSON.stringify(corps) }), env, {}); return { statut: x.status, j: await x.json() }; };
    const depuis = async (ip, chemin, corps, cle = "CODEPAL99") => { const x = await W.fetch(new Request("https://banc" + chemin, { method: "POST", headers: { "x-code": cle, "cf-connecting-ip": ip, "content-type": "application/json" }, body: JSON.stringify(corps) }), env, {}); return { statut: x.status, j: await x.json() }; };
    const garee = () => de(nom).length === 1 && de(nom)[0].type === "A" && de(nom)[0].content === "192.0.2.1" && srvDe().data.target === nom && srvDe().data.port === 25602;
    r = await admin("/admin/reglages", { sansVps: true });
    verifie("sans VPS : réglé", r.j.sansVps === true, r.j);
    await appel("/dns", { bedrockIntegre: true });
    await admin("/admin/dns", { id: "petit-bois" });
    await admin("/admin/dns", { id: "monde-pal" });
    verifie("sans VPS, personne n'héberge : A garée, SRV vers le nom, plus de CNAME ni de j-", garee() && !aDirect() && !entrees.some((e) => e.type === "CNAME"), entrees);
    const adr = JSON.parse(objets.get("registre/serveurs.json")).serveurs["petit-bois"].adresses;
    verifie("sans VPS : même adresse et mêmes ports, rien du relais", adr.java === nom && adr.portBedrock === "19202" && adr.bedrock === nom && !JSON.stringify(adr).includes("relais"), adr);
    r = await appel("/serveur");
    verifie("sans VPS : l'appli reçoit ses ports, sans relais", r.j.relais && r.j.relais.hote === null && r.j.relais.java === 25602 && r.j.relais.bedrock === 19202, r.j.relais);
    r = await admin("/admin/serveur", { id: "neuf", nom: "Neuf", nouveau: true, dns: "neuf", relais: "libre" });
    verifie("sans VPS : un nouveau serveur prend le premier numéro libre", r.j.ok && r.j.relais === "e1", r.j);
    r = await admin("/admin/serveur", { id: "neuf", dns: "minecraft" });
    verifie("« minecraft » reste réservé à Survie Lagon", r.statut === 400 && r.j.erreur === "sous-domaine", r.j);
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
    ouverts.add("82.66.1.2:25602"); ouverts.add("82.66.1.2:25565"); ouverts.add("82.66.1.2:19202");
    p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", port25565: true, portBedrock: 19202 });
    verifie("sans VPS, joignable : A vers la box, SRV inchangé", r.j.direct && r.j.joignable && r.j.p25565 && r.j.bedrock && de(nom)[0].content === "82.66.1.2" && de(nom)[0].ttl === 60 && srvDe().data.target === nom, [r.j, entrees]);
    ouverts.delete("82.66.1.2:25602");
    await coord.alarm(); await coord.alarm();
    r = await appel("/etat");
    verifie("sans VPS, port refermé : l'adresse garde la box, /etat le dit sans l'IP", de(nom)[0].content === "82.66.1.2" && r.j.direct.injoignable === true && !JSON.stringify(r.j).includes("82.66"), [r.j.direct, de(nom)]);
    ouverts.add("82.66.1.2:25602");
    await coord.alarm();
    r = await appel("/etat");
    verifie("port rouvert : plus d'avertissement", r.j.direct && !r.j.direct.injoignable, r.j.direct);
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.4" });
    verifie("nouvelle IP pas encore joignable : le DNS la vise quand même, et le dit", r.j.direct && r.j.joignable === false && de(nom)[0].content === "82.66.1.4", [r.j, de(nom)]);
    // IPv6 seulement (4G, IPv4 partagée).
    ecoutes.clear();
    ouverts.add("[2a01:cb00::5]:25005");
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.4", ip6: "2a01:cb00::5" });
    verifie("IPv6 seulement : SRV vers j-, AAAA seule, A du nom garée", r.j.ipv6 && r.j.joignable && aDirect().type === "AAAA" && de("j-" + nom).length === 1 && de(nom)[0].content === "192.0.2.1" && srvDe().data.target === "j-" + nom && srvDe().data.port === 25005, [r.j, entrees]);
    r = await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2", ip6: "2a01:cb00::5" });
    verifie("IPv4 revenue : préférée, AAAA partie", r.j.joignable && !r.j.ipv6 && !aDirect() && de(nom)[0].content === "82.66.1.2" && srvDe().data.target === nom && srvDe().data.port === 25602, [r.j, entrees]);
    await appel("/liberer", { jeton: p.j.jeton });
    verifie("arrêt : adresse garée, jamais effacée", garee() && !aDirect(), entrees);
    p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
    await appel("/direct", { jeton: p.j.jeton, port: 25602, ip: "82.66.1.2" });
    coord.s.verrou.signal = Date.now() - 2 * 60 * 1000;
    await coord.alarm();
    verifie("hôte muet : adresse garée", garee() && coord.s.direct === null, [de(nom), coord.s.direct]);
    await appel("/liberer", { jeton: p.j.jeton });
    // Palworld : l'essai TCP fait foi pour le port UDP ; pas de SRV.
    ecoutes.set("82.66.1.9:19205", mot);
    let q = await depuis("82.66.1.9", "/prendre", { machine: "pc-pal", pseudo: "Ami" }, "CODEPALW77");
    const jp = q.j.jeton;
    await depuis("82.66.1.6", "/direct/essai", { port: 19205, mot }, "CODEPALW77");
    q = await depuis("82.66.1.6", "/direct", { jeton: jp, port: 19205, udp: true }, "CODEPALW77");
    verifie("Palworld, essai raté : visé, mais dit injoignable", q.j.direct && q.j.joignable === false && de("monde-pal.exemple.fr")[0].content === "82.66.1.6", q.j);
    await depuis("82.66.1.9", "/direct/essai", { port: 19205, mot }, "CODEPALW77");
    q = await depuis("82.66.1.9", "/direct", { jeton: jp, port: 19205, udp: true }, "CODEPALW77");
    verifie("Palworld après l'essai : joignable", q.j.joignable === true && de("monde-pal.exemple.fr")[0].content === "82.66.1.9" && !de("_minecraft._tcp.monde-pal.exemple.fr").length, [q.j, entrees]);
    instances.get("monde-pal").s.essai.quand -= 62 * 60 * 1000;
    q = await depuis("82.66.1.10", "/direct", { jeton: jp, port: 19205, udp: true }, "CODEPALW77");
    verifie("Palworld, une heure plus tard et nouvelle IP de la box : toujours joignable", q.j.joignable === true && de("monde-pal.exemple.fr")[0].content === "82.66.1.10", q.j);
    await depuis("82.66.1.10", "/liberer", { jeton: jp }, "CODEPALW77");
    // Garde d'entrée : l'IPv6 d'un PC change, son /64 reste.
    await depuis("2a01:cb00:1:2::aaaa", "/acces/jeton", { pseudo: "Ami" });
    r = await appel("/direct/entree", { pseudo: "Ami", ip: "2a01:cb00:1:2:1111:2222:3333:4444", nom });
    verifie("garde d'entrée : même connexion IPv6, autre adresse : entre", r.j.entre === true, r.j);
    r = await appel("/direct/entree", { pseudo: "Ami", ip: "2a01:cb00:1:3::1", nom });
    verifie("garde d'entrée : autre connexion IPv6 : pseudo pris", r.j.entre === false && r.j.raison === "pris", r.j);
    // « Je veux jouer » depuis le site.
    env.CLE_SITE = "cle-du-site";
    const site = async (corps, cle = "cle-du-site") => { const x = await W.fetch(new Request("https://banc/site/envie", { method: "POST", headers: { "x-site-cle": cle, "x-ip-visiteur": "5.5.5.5", "content-type": "application/json" }, body: JSON.stringify(corps) }), env, {}); return { statut: x.status, j: await x.json() }; };
    coord.s.connus = { ...(coord.s.connus || {}), ami: "Ami" };
    r = await site({ id: "petit-bois", pseudo: "ami" });
    const envies = (await appel("/etat")).j.envies;
    verifie("« Je veux jouer » du site : gardé sous le vrai pseudo", r.j.garde === true && envies.some((e) => e.pseudo === "Ami"), [r.j, envies]);
    coord.s.acces.joueurs[".amibedrock"] = { pseudo: ".AmiBedrock", ips: {}, par: "déjà venu", quand: Date.now() };
    r = await site({ id: "petit-bois", pseudo: ".AmiBedrock" });
    verifie("« Je veux jouer » : un pote Bedrock accepté aussi", r.j.garde === true && r.j.connu === true, r.j);
    r = await site({ id: "petit-bois", pseudo: "JamaisVu" });
    verifie("« Je veux jouer » : pseudo jamais vu ici, rien", r.j.garde === false && r.j.connu === false, r.j);
    r = await site({ id: "petit-bois", pseudo: "ami" }, "faux");
    verifie("« Je veux jouer » : seulement par le site", r.statut === 403, r.j);
    delete env.CLE_SITE;
    // Retour en arrière.
    await admin("/admin/supprimer", { id: "neuf" });
    r = await admin("/admin/reglages", { sansVps: false });
    await admin("/admin/dns", { id: "petit-bois" });
    verifie("relais remis : CNAME et SRV du relais revenus", r.j.sansVps === false && de(nom).length === 1 && de(nom)[0].type === "CNAME" && srvDe().data.target === "relais.exemple.fr", [r.j, entrees]);
    globalThis.connecterFactice = prise;
  }
  api.close();
  delete globalThis.connecterFactice;
}
// Adresse bloquée chez l'hôte (antivirus) : la liste des serveurs de Minecraft dit qui doit agir.
{
  const p = await appel("/prendre", { machine: "pc-hote", pseudo: "Ami" });
  await appel("/signal", { jeton: p.j.jeton, etat: "enligne", joueurs: [], souci: { code: "exe", texte: "antivirus" } });
  paperMuet = true;
  t = await connecter("", { suivant: 1, statut: true });
  verifie("bloqué chez l'hôte : la liste le dit, avec quoi faire", t.includes("Bloqué") && t.includes("Antivirus de Ami : voir Cloudex"), t);
  t = await connecter("Ami");
  verifie("bloqué chez l'hôte : la connexion explique", t.includes("l'antivirus de son PC bloque"), t);
  paperMuet = false;
  await appel("/liberer", { jeton: p.j.jeton });
}
// Routes du relais : seulement depuis le VPS
ipVue = "1.2.3.4";
const rr = await (await fetch("http://127.0.0.1:8787/relais/entree", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ port: 25602, pseudo: "Pirate", ip: "9.9.9.9" }) })).json();
verifie("/relais/entree refusé hors VPS", rr.erreur === "relais", rr);
// Worker injoignable : l'ami déjà entré passe, un inconnu non
ipVue = "203.0.113.10";
srv.close(); srv.closeAllConnections();
t = await connecter("Ami");
verifie("Worker en panne : ami déjà entré passe", t === "BIENVENUE", t);
t = await connecter("Autre");
verifie("Worker en panne : inconnu refusé avec message", t.includes("Impossible de vérifier"), t);
t = await connecter("", { suivant: 1 });
verifie("liste des serveurs inchangée (passe au serveur)", t === "BIENVENUE", t);
aig.kill();
console.log("\n" + ok + " réussis, " + ko + " en échec");
if (ko) console.log(journalAig);
process.exit(ko ? 1 : 0);
