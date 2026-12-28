// Banc de la page publique d'un serveur : site/worker.js relié au Worker cloudex-serveurs, en mémoire.
// node banc-site.mjs <dépôt>   (copie worker.js en remplaçant les imports de fichiers par des textes)
import { readFileSync, writeFileSync, mkdtempSync, rmSync } from "node:fs";
import { gzipSync } from "node:zlib";
import { createHash } from "node:crypto";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { execFileSync } from "node:child_process";
const depot = process.argv[2];
const dossier = mkdtempSync(join(tmpdir(), "banc-site-"));
const src = readFileSync(join(depot, "site/worker.js"), "utf8")
  .replace(/import (\w+) from "\.\/[^"]+";/g, (_, n) => `const ${n} = "<page ${n}>";`);
writeFileSync(join(dossier, "site.mjs"), src);
writeFileSync(join(dossier, "pack.js"), readFileSync(join(depot, "site/pack.js"), "utf8"));
const Site = (await import(join(dossier, "site.mjs"))).default;
// Le même Worker avec ses vraies pages : l'accueil et le lien vers l'appli d'une installation guidée.
writeFileSync(join(dossier, "site-pages.mjs"), readFileSync(join(depot, "site/worker.js"), "utf8")
  .replace(/import (\w+) from "\.\/([^"]+)";/g, (_, n, fichier) => `const ${n} = ${/\.html$/.test(fichier) ? JSON.stringify(readFileSync(join(depot, "site", fichier), "utf8")) : '""'};`));
const SitePages = (await import(join(dossier, "site-pages.mjs"))).default;
const jeu = await import(join(depot, "app/src/worker/cloudex-serveurs.js"));

const objets = new Map();
const flux = (v) => new Response(v).body;
const SEAU = {
  async get(k) { if (!objets.has(k)) return null; const o = objets.get(k);
    return { body: flux(o.v), size: o.v.length, async text() { return new TextDecoder().decode(o.v); }, async json() { return JSON.parse(await this.text()); } }; },
  async head(k) { return objets.has(k) ? { key: k, size: objets.get(k).v.length } : null; },
  async put(k, v, opt = {}) { const b = typeof v === "string" ? new TextEncoder().encode(v) : v instanceof Uint8Array ? v : new Uint8Array(await new Response(v).arrayBuffer());
    objets.set(k, { v: b, meta: opt.customMetadata, quand: new Date(Date.now() + objets.size) }); return { key: k }; },
  async delete(k) { for (const x of [].concat(k)) objets.delete(x); },
  async list({ prefix = "" } = {}) { return { objects: [...objets.keys()].filter((k) => k.startsWith(prefix)).map((key) => ({ key, size: objets.get(key).v.length, uploaded: objets.get(key).quand, customMetadata: objets.get(key).meta })), truncated: false }; },
};
const instances = new Map();
const envJeu = { SEAU, ADMIN: "admin-test", DOMAINE: "exemple.fr", ZONE_DNS: "zone-essai", SITE: "https://cloudex.exemple.fr" };
envJeu.COORD = { idFromName: (n) => n, get: (id) => { if (!instances.has(id)) { const st = new Map();
  instances.set(id, new jeu.Coordinateur({ storage: { get: async (k) => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } }, blockConcurrencyWhile: (f) => f() }, envJeu)); }
  const o = instances.get(id); return { fetch: (r) => o.fetch(r) }; } };
let appelsJeu = [];
const envSite = { JEU: { fetch: (req) => { appelsJeu.push(req.method + " " + new URL(req.url).pathname + " " + [...req.headers.keys()].join(",")); return jeu.default.fetch(req, envJeu, {}); } } };

let ok = 0, ko = 0;
const verifie = (nom, cond, detail) => { if (cond) { ok++; console.log("OK  ", nom); } else { ko++; console.log("ECHEC", nom, JSON.stringify(detail)); } };
async function jeuAppel(chemin, { methode = "GET", entetes = {}, corps } = {}) {
  const r = await jeu.default.fetch(new Request("https://banc" + chemin, { method: methode, headers: { "content-type": "application/json", ...entetes }, body: corps ? JSON.stringify(corps) : undefined }), envJeu, {});
  return { statut: r.status, j: await r.json().catch(() => null) };
}
async function site(chemin, { methode = "GET", entetes = {} } = {}) {
  const r = await Site.fetch(new Request("https://cloudex.exemple.fr" + chemin, { method: methode, headers: entetes }), envSite, { waitUntil() {} });
  const t = await r.text();
  let j = null; try { j = JSON.parse(t); } catch (e) {}
  return { statut: r.status, j, t, r };
}
const sha = (b) => createHash("sha256").update(b).digest("hex");
async function deposer(salon, contenu) {
  const b = Buffer.isBuffer(contenu) ? contenu : Buffer.from(contenu); const h = sha(b);
  await SEAU.put(salon + "/objets/" + h, new Uint8Array(gzipSync(b))); return { h, t: b.length };
}

// Plusieurs serveurs, dont un d'un jeu que Cloudex ne fait plus tourner, et une clé playit d'avant à ne pas laisser passer.
await SEAU.put("registre/serveurs.json", JSON.stringify({ serveurs: {
  survie: { nom: "Survie Lagon", dns: "survie.exemple.fr", code: "ABCD-EFGH-JKMN", playit: "secret-playit = 1", relais: "e3", adresses: { java: "minecraft.exemple.com", bedrock: "survie.wdn.gg", portBedrock: "443", nethernet: true } },
  foret: { nom: "La forêt", code: "PQRS-TUVW-XYZ2", jeu: "retire" },
  cache: { nom: "Caché", code: "CACH-ECAC-HECA", prive: true },
  pal: { nom: "Palpagos", code: "PALW-ORLD-PALW", jeu: "palworld", palworld: { motDePasse: "MOTD-EPAL" } },
}, supprimes: { vieux: { nom: "Ancien", code: "VIEU-XVIE-UXVI" } } }));
const mc = { "x-code": "ABCD-EFGH-JKMN" };

// Petit encodeur NBT pour le banc : [type, valeur] ; compound = objet, liste = [9, typeElem, [...]].
function nbtEnc(racine) {
  const parts = [];
  const str = (t) => { const b = Buffer.from(t); const l = Buffer.alloc(2); l.writeUInt16BE(b.length); parts.push(l, b); };
  const val = (type, v) => {
    const b = (n, f) => { const x = Buffer.alloc(n); f(x); parts.push(x); };
    if (type === 1) b(1, (x) => x.writeInt8(v));
    else if (type === 3) b(4, (x) => x.writeInt32BE(v));
    else if (type === 4) b(8, (x) => x.writeBigInt64BE(BigInt(v)));
    else if (type === 5) b(4, (x) => x.writeFloatBE(v));
    else if (type === 6) b(8, (x) => x.writeDoubleBE(v));
    else if (type === 8) str(v);
    else if (type === 9) { b(1, (x) => x.writeInt8(v[0])); b(4, (x) => x.writeInt32BE(v[1].length)); for (const e of v[1]) val(v[0], e); }
    else if (type === 10) { for (const [k, [t, w]] of Object.entries(v)) { b(1, (x) => x.writeInt8(t)); str(k); val(t, w); } parts.push(Buffer.from([0])); }
  };
  parts.push(Buffer.from([10])); str(""); val(10, racine);
  return gzipSync(Buffer.concat(parts));
}

// Le Cache API de Cloudflare ; à retirer (delete globalThis.caches) en fin de bloc.
function fauxCache() {
  const garde = new Map(), cleDe = (c) => (typeof c === "string" ? c : c.url);
  globalThis.caches = { default: {
    async match(c) { const x = garde.get(cleDe(c)); return x ? x.clone() : undefined; },
    async put(c, x) { garde.set(cleDe(c), x); } } };
  return garde;
}

let r = await site("/petit-bois");
verifie("page /<id> servie, CSP avec mc-heads.net et assets.mcasset.cloud", r.statut === 200 && r.t === "<page pageServeur>" &&
  [/img-src 'self' data: https:\/\/mc-heads\.net/, /img-src[^;]*assets\.mcasset\.cloud/, /connect-src 'self' https:\/\/assets\.mcasset\.cloud/]
    .every((x) => x.test(r.r.headers.get("content-security-policy"))), [r.statut, r.r.headers.get("content-security-policy")]);
r = await site("/presentation");
// La landing n'admet que mc-heads.net en plus (têtes du menu « Mes serveurs »), ni mcasset ni iframe.
verifie("landing inchangée", r.t === "<page page>" && /img-src 'self' data: https:\/\/mc-heads\.net;/.test(r.r.headers.get("content-security-policy")) && /frame-ancestors 'none'/.test(r.r.headers.get("content-security-policy")), r.t);
r = await site("/Pas_un_id");
verifie("chemin qui n'est pas un id : 404", r.statut === 404, r.statut);
r = await site("/api/serveur?id=inconnu");
verifie("serveur inconnu : 404", r.statut === 404, r.j);
r = await site("/api/serveur?id=vieux");
verifie("serveur supprimé : 404", r.statut === 404, r.j);
r = await site("/api/serveur?id=cache");
verifie("serveur privé : 404", r.statut === 404, r.j);
r = await site("/api/serveur?id=../registre");
verifie("id mal formé : 404 sans appel", r.statut === 404, r.j);
r = await site("/api/serveur?id=survie", { methode: "POST" });
{ // un Cloudex qui suit un autre cloud demande où est celui-ci
  const ou = async (code, env) => { const x = await Site.fetch(new Request("https://cloudex.exemple.fr/api/cloud", { headers: code ? { "X-Code": code } : {} }), { ...envSite, ...env }, {}); return [x.status, (await x.json()).url]; };
  const CLOUD = "https://cloudex-serveurs.exemple.workers.dev";
  const [bon, faux, sans] = [await ou("abcd efgh jkmn", { CLOUD }), await ou("ZZZZ-ZZZZ-ZZZZ", { CLOUD }), await ou("", { CLOUD })];
  verifie("adresse du cloud : à qui a le code d'un serveur, à personne d'autre", bon[0] === 200 && bon[1] === CLOUD && faux[0] === 403 && !faux[1] && sans[0] === 403 && !sans[1], [bon, faux, sans]);
}
verifie("POST refusé", r.statut === 405, r.statut);

r = await site("/api/serveur?id=survie");
verifie("serveur libre, sans code", r.statut === 200 && r.j.nom === "Survie Lagon" && r.j.hebergeur === null && r.j.generation === 0, r.j);
verifie("ni code, ni clé playit, ni emplacement", !/ABCD|secret|jeton|relais/.test(r.t), r.t);
verifie("l'adresse n'est pas publique", !/adresses|exemple\.com|wdn\.gg/.test(r.t), r.t);
{
  // L'adresse : avec le code du serveur, jamais sans, et chaque essai compte dans la limite.
  const demander = async (corps, plus = {}) => {
    const q = await Site.fetch(new Request("https://cloudex.exemple.fr/api/adresses", { method: "POST", headers: { origin: "https://cloudex.exemple.fr", "content-type": "application/json", "cf-connecting-ip": "203.0.113.9" }, body: JSON.stringify(corps) }), { ...envSite, CLE_SITE: "cle", ...plus }, {});
    return { statut: q.status, j: await q.json() };
  };
  envJeu.CLE_SITE = "cle";
  let q = await demander({ id: "survie" });
  verifie("adresse sans code : refusée", !q.j.adresses && q.j.erreur === "code", q);
  q = await demander({ id: "survie", code: "PQRS-TUVW-XYZ2" });
  verifie("adresse avec le code d'un autre serveur : refusée", q.statut === 403 && !q.j.adresses, q);
  q = await demander({ id: "survie", code: "ABCD-EFGH-JKMN" });
  verifie("adresse avec le bon code : Java et Bedrock", q.j.adresses && q.j.adresses.java === "minecraft.exemple.com" && q.j.adresses.bedrock === "survie.wdn.gg", q);
  q = [await demander({ id: "pal", code: "PALW-ORLD-PALW" }), await demander({ id: "pal" })];
  verifie("Palworld : le mot de passe avec le code, jamais sans", q[0].j.motDePasse === "MOTD-EPAL" && !JSON.stringify(q[1].j).includes("MOTD"), q);
  q = await demander({ id: "cache", code: "CACH-ECAC-HECA" });
  verifie("adresse d'un serveur privé : 404", q.statut === 404, q);
  q = await demander({ id: "survie", code: "ABCD-EFGH-JKMN" }, { LIMITE: { limit: async () => ({ success: false }) } });
  verifie("trop d'essais de code : 429", q.statut === 429 && !q.j.adresses, q);
  // Cloudex.zip : libre sans code ; un mauvais code est dit tout de suite.
  const deLaPage = { origin: "https://cloudex.exemple.fr", "content-type": "application/json" };
  const zip = async (corps) => (await Site.fetch(new Request("https://cloudex.exemple.fr/telecharger", { method: "POST", headers: deLaPage, body: JSON.stringify(corps) }), { ...envSite, CLE_SITE: "cle", CODE_INVITATION: "INVI-TATI-ONXX", SEAU: { get: async () => ({ body: "zip", size: 3 }) } }, {})).status;
  const statuts = [await zip({ id: "survie", code: "ABCD-EFGH-JKMN" }), await zip({ code: "INVI-TATI-ONXX" }), await zip({ id: "survie", code: "PQRS-TUVW-XYZ2" }), await zip({ id: "survie" }), await zip({}), await zip({ code: "abcd efgh jkmn" }), await zip({ code: "ZZZZ-ZZZZ-ZZZZ" })];
  verifie("télécharger : sans code ou avec un bon, jamais avec un mauvais", statuts.join() === "200,200,403,200,200,200,403", statuts);
  // Un ticket dans un navigateur déjà connecté : une question seulement si c'est un autre compte, encore bon.
  {
    const [moi, autre] = ["a", "b"].map((x) => x.repeat(64)), secret = "c".repeat(64), cles = [];
    let relie = true;
    const JEU = { fetch: async (q) => new Response(JSON.stringify(new URL(q.url).pathname === "/site/compte" ? { relie, pseudo: "Tom" } : { ok: true, session: autre + "." + secret, duree: 60 })) };
    const entrer = async (corps, cookie, plus) => { const q = await Site.fetch(new Request("https://cloudex.exemple.fr/api/compte/entrer", { method: "POST", headers: { ...deLaPage, ...(cookie ? { cookie: "__Host-cloudex=" + cookie + "." + secret } : {}), ...plus }, body: JSON.stringify(corps) }),
      { JEU, CLE_SITE: "cle", LIMITE: { limit: async ({ key }) => { cles.push(key); return { success: true }; } } }, {}); return [(await q.json()).erreur || "entre", !!q.headers.get("set-cookie")].join(); };
    const ticket = autre + "." + secret, vus = [await entrer({ ticket }, moi), await entrer({ ticket, remplacer: true }, moi), await entrer({ ticket }, autre), await entrer({ ticket }), await entrer({ phrase: "loup lune sable vent" }, moi)];
    relie = false; vus.push(await entrer({ ticket }, moi));
    verifie("ticket d'un autre compte : rien ne change sans un oui, sans question sinon", vus.join(" ") === "autre,false entre,true entre,true entre,true entre,true entre,true", vus);
    cles.length = 0;
    for (const ip of ["2a01:cb00:1:2:1111:2222:3333:4444", "2a01:cb00:1:2::1", "2a01:cb00:1:3::1", "2a01::5:6:7:8:9", "203.0.113.9"]) await entrer({ ticket }, null, { "cf-connecting-ip": ip });
    verifie("limites : une clé par connexion (/64 en IPv6)", cles.join(" ") === "compte:2a01:cb00:1:2::/64 compte:2a01:cb00:1:2::/64 compte:2a01:cb00:1:3::/64 compte:2a01:0:0:5::/64 compte:203.0.113.9", cles);
  }
  {
    const { deSonProjet } = await import(join(dossier, "pack.js")), chez = "https://cdn.modrinth.com/data/AANobbMI/";
    const lus = ["versions/mc1.16.5-0.2.0/sodium-fabric-mc1.16.5-0.2.0%2Bbuild.4.jar", "versions/zbmz8DKR/Lucky%20Blocks%20v1.3.3%20%5B26.3%5D.zip", "../P7dR8mSH/versions/abcdefgh/x.jar", "%2e%2e/P7dR8mSH/versions/abcdefgh/x.jar", ".\t./P7dR8mSH/versions/abcdefgh/x.jar", "versions/..%2f..%2fP7dR8mSH/x.jar", "icon.png"].map((x) => +deSonProjet({ projet: "AANobbMI", url: chez + x }));
    verifie("pack : seulement un fichier rangé sous son projet", lus.join("") === "1100000", lus);
  }
  // Venu d'une invitation : son code part dans le zip, lisible par un vrai lecteur ; le reste du zip ne bouge pas.
  {
    const d = mkdtempSync(join(tmpdir(), "zip-")), py = (code, ...a) => execFileSync("python3", ["-I", "-c", code, ...a]).toString().trim();
    py("import sys,zipfile\nz=zipfile.ZipFile(sys.argv[1],'w',zipfile.ZIP_DEFLATED)\nz.writestr('Cloudex/Cloudex.exe','x'*9000)\nz.writestr('Cloudex/app/connexion.txt','url=https://jeu')\nz.close()", join(d, "a.zip"));
    const base = readFileSync(join(d, "a.zip"));
    const lire = async (corps) => {
      const rep = await Site.fetch(new Request("https://cloudex.exemple.fr/telecharger", { method: "POST", headers: deLaPage, body: JSON.stringify(corps) }), { ...envSite, CLE_SITE: "cle", CODE_INVITATION: "INVI-TATI-ONXX", SEAU: { get: async () => ({ body: base, size: base.length }) } }, {});
      const o = Buffer.from(await rep.arrayBuffer()); writeFileSync(join(d, "b.zip"), o);
      return py("import sys,zipfile\nz=zipfile.ZipFile(sys.argv[1])\nprint(z.testzip(),len(z.read('Cloudex/Cloudex.exe')),[z.read(n).decode() for n in z.namelist() if 'invitation' in n])", join(d, "b.zip")) + " " + (String(o.length) === rep.headers.get("Content-Length"));
    };
    const zips = [await lire({ code: " abcd efgh jkmn@lagon" }), await lire({ code: "INVI-TATI-ONXX", heberger: true }), await lire({ id: "survie", code: "ABCD-EFGH-JKMN", heberger: true })];
    verifie("télécharger : le code du serveur (et « Héberger » s'il était demandé) dans le zip, pas celui d'invitation du site", zips.join() === "None 9000 ['ABCD-EFGH-JKMN'] true,None 9000 [] true,None 9000 ['ABCD-EFGH-JKMN\\nheberger'] true", zips);
    rmSync(d, { recursive: true });
  }
  delete envJeu.CLE_SITE;
}
r = await site("/api/joueurs?id=survie");
verifie("monde jamais hébergé : aucun joueur", r.statut === 200 && r.j.joueurs.length === 0, r.j);

let p = await jeuAppel("/prendre", { methode: "POST", entetes: mc, corps: { machine: "pc-hote", pseudo: "Kenzo" } });
const jeton = p.j.jeton;
await jeuAppel("/signal", { methode: "POST", entetes: mc, corps: { jeton, etat: "enligne", joueurs: ["Tom"] } });
const u1 = "11111111-2222-3333-4444-555555555555", u2 = "00000000-0000-0000-0009-01f2b3c4d5e6", u3 = "33333333-3333-3333-3333-333333333333";
const f = {
  "world/level.dat": await deposer("survie", nbtEnc({ Data: [10, { DayTime: [4, 3283 * 24000 + 12000], Version: [10, { Name: [8, "26.2"], Id: [3, 4000] }], ServerBrands: [9, [8, ["Paper"]]] }] })),
  "usercache.json": await deposer("survie", JSON.stringify([
    { name: "Tom", uuid: u1, expiresOn: "2027-01-10 21:15:00 +0100" },
    { name: ".Lea", uuid: u2, expiresOn: "2027-01-01 10:00:00 +0100" },
    { name: "Banni", uuid: u3, expiresOn: "2027-01-01 10:00:00 +0100" }])),
  "banned-players.json": await deposer("survie", JSON.stringify([{ uuid: u3, name: "Banni", reason: "x" }])),
  ["world/players/stats/" + u3 + ".json"]: await deposer("survie", JSON.stringify({ stats: { "minecraft:custom": { "minecraft:play_time": 20 * 60 } } })),
  ["world/players/stats/" + u1 + ".json"]: await deposer("survie", JSON.stringify({ stats: { "minecraft:custom": { "minecraft:play_time": 20 * 3600 * 5, "minecraft:deaths": 3, "minecraft:mob_kills": 42, "minecraft:walk_one_cm": 250000 }, "minecraft:killed": { "minecraft:ender_dragon": 1 }, "minecraft:mined": { "minecraft:stone": 100, "minecraft:dirt": 20 } } })),
  ["world/players/data/" + u1 + ".dat"]: await deposer("survie", nbtEnc({
    Health: [5, 17.5], foodLevel: [3, 18], XpLevel: [3, 30], XpP: [5, 0.5], SelectedItemSlot: [3, 2], playerGameType: [3, 0],
    Dimension: [8, "minecraft:the_nether"], Pos: [9, [6, [10.7, 64, -20.2]]],
    Inventory: [9, [10, [
      { Slot: [1, 2], id: [8, "minecraft:diamond_sword"], count: [3, 1], components: [10, { "minecraft:enchantments": [10, { "minecraft:sharpness": [3, 5], "minecraft:mending": [3, 1] }], "minecraft:damage": [3, 300], "minecraft:custom_name": [10, { text: [8, "Excalibur"] }] }] },
      { Slot: [1, 12], id: [8, "minecraft:oak_log"], count: [3, 64] }, { Slot: [1, 13], id: [8, "x\" onerror=\"y"], count: [3, 1] }]]],
    equipment: [10, { head: [10, { id: [8, "minecraft:netherite_helmet"], count: [3, 1] }], offhand: [10, { id: [8, "minecraft:shield"], count: [3, 1] }] }],
    EnderItems: [9, [10, [{ Slot: [1, 0], id: [8, "minecraft:elytra"], count: [3, 1] }]]],
  })),
  ["world/players/stats/" + u2 + ".json"]: await deposer("survie", JSON.stringify({ stats: { "minecraft:custom": { "minecraft:play_time": 20 * 600 } } })),
};
p = await jeuAppel("/monde", { methode: "POST", entetes: mc, corps: { jeton, base: 0, fichiers: f } });
verifie("(banc) génération publiée", p.statut === 200 && p.j.generation === 1, p.j);

r = await site("/api/serveur?id=survie");
verifie("hébergé par Kenzo, Tom en jeu", r.j.hebergeur && r.j.hebergeur.pseudo === "Kenzo" && r.j.hebergeur.etat === "enligne" && r.j.hebergeur.joueurs[0] === "Tom", r.j);
verifie("identifiant du PC non transmis", !("machine" in r.j.hebergeur) && !/pc-hote/.test(r.t), r.t);
verifie("historique : génération 1 par Kenzo", r.j.generations.length === 1 && r.j.generations[0].par === "Kenzo", r.j.generations);
appelsJeu = [];
r = await site("/api/joueurs?id=survie");
const tom = r.j.joueurs.find((j) => j.nom === "Tom"), lea = r.j.joueurs.find((j) => j.nom === ".Lea");
verifie("Tom : 5 h, 3 morts, 42 créatures, 3 km, dragon, 120 blocs", tom && tom.secondes === 18000 && tom.morts === 3 && tom.creatures === 42 && tom.km === 3 && tom.dragon === 1 && tom.blocsMines === 120, tom);
verifie("Tom : dernière venue un mois du calendrier avant l'expiration", tom && new Date(tom.derniere).toISOString().startsWith("2026-12-10T20:15"), tom && new Date(tom.derniere).toISOString());
verifie("Léa : joueuse Bedrock", lea && lea.bedrock && lea.secondes === 600, lea);
verifie("monde : jour 3284, Minecraft 26.2 (level.dat)", r.j.monde && r.j.monde.jour === 3284 && r.j.monde.version === "26.2", r.j.monde);
verifie("le site n'appelle que /public/ en GET, sans clé", appelsJeu.every((a) => /^GET \/public\//.test(a) && !/x-code|x-admin|x-cle/.test(a)), appelsJeu);

r = await site("/api/joueur?id=survie&uuid=" + u1);
const fi = r.j || {};
verifie("fiche : vie 17,5, faim 18, niveau 30, Nether", r.statut === 200 && fi.vie === 17.5 && fi.faim === 18 && fi.niveau === 30 && fi.dimension === "the_nether" && fi.pos.join() === "10,64,-21", fi);
const epee = (fi.inventaire || []).find((o) => o.slot === 2);
verifie("fiche : un objet dont le nom n'est pas un identifiant est laissé de côté", (fi.inventaire || []).length > 1 && !/onerror/.test(JSON.stringify(fi)), fi.inventaire);
verifie("fiche : épée nommée, enchantée, usée", epee && epee.id === "diamond_sword" && epee.nom === "Excalibur" && epee.degats === 300 && epee.ench.some((e) => e[0] === "sharpness" && e[1] === 5), epee);
verifie("fiche : casque et bouclier", fi.equipement && fi.equipement.head.id === "netherite_helmet" && fi.equipement.offhand.id === "shield", fi.equipement);
verifie("fiche : coffre de l'Ender jamais renvoyé", !/elytra|EnderItems/i.test(r.t), r.t);
r = await site("/api/joueur?id=survie&uuid=pas-un-uuid");
verifie("fiche : uuid mal formé : 400", r.statut === 400, r.j);
r = await site("/api/joueur?id=survie&uuid=" + u2);
verifie("fiche : joueur sans fichier : 404", r.statut === 404, r.j);

r = await site("/api/serveur?id=foret");
verifie("serveur d'un jeu retiré : pas de page publique", r.statut === 404, r.j);
r = await jeuAppel("/public/serveur?id=survie", { methode: "POST" });
verifie("route publique du Worker des serveurs : POST refusé", r.statut === 405, r);

{
  const l = await site("/api/joueurs?id=survie");
  verifie("joueur banni (banned-players.json) absent de la page", l.j && !l.j.joueurs.some((j) => j.uuid === u3) && l.j.joueurs.some((j) => j.nom === "Tom"), l.j && l.j.joueurs.map((j) => j.nom));
  const f = await site("/api/joueur?id=survie&uuid=" + u3);
  verifie("fiche d'un joueur banni : 404", f.statut === 404, f.statut);
}
// Le récap d'un mois passe par le site avec son mois.
{
  const d = Date.parse("2026-03-10T20:00:00Z"), j = (t) => ({ "custom/play_time": t * 72000, "mined/stone": t });
  await SEAU.put("survie/releves/2026-03.json", JSON.stringify({ v: 1, vus: { [u1]: "x" }, noms: { [u1]: "Tom" }, releves: [{ g: 1, d, j: { [u1]: j(20) } }, { g: 2, d: d + 86400000, j: { [u1]: j(23) } }] }));
  r = await site("/api/recap?id=survie&mois=2026-03");
  verifie("récap du mois demandé", r.statut === 200 && r.j.mois === "2026-03" && r.j.joueurs[u1].secondes === 3 * 3600, r);
}
// Joueurs masqués (registre.serveurs.<id>.joueursMasques) : absents de la liste, fiche en 404.
{
  const reg = JSON.parse(await (await SEAU.get("registre/serveurs.json")).text());
  reg.serveurs.survie.joueursMasques = [u2.toUpperCase()];
  await SEAU.put("registre/serveurs.json", JSON.stringify(reg));
  const heure = Date.now;
  Date.now = () => heure() + 30100;   // le Worker garde le registre 30 s
  const l = await site("/api/joueurs?id=survie");
  verifie("joueur masqué absent de la liste, les autres restent", l.j && !l.j.joueurs.some((j) => j.uuid === u2) && l.j.joueurs.some((j) => j.nom === "Tom"), l.j && l.j.joueurs.map((j) => j.nom));
  const f = await site("/api/joueur?id=survie&uuid=" + u2);
  verifie("fiche d'un joueur masqué : 404", f.statut === 404, f.statut);
}
// Échecs passagers (source d'images en panne, fichier du monde illisible un instant) : ils ne
// doivent pas rester en cache un jour ou une semaine. Faux cache et fausse source, le temps du bloc.
{
  const garde = fauxCache();
  const vraiFetch = globalThis.fetch, vraiGet = SEAU.get;
  let amont = () => new Response("panne", { status: 503 }), appelsAmont = 0;
  globalThis.fetch = async () => { appelsAmont++; return amont(); };
  const lus = [];
  SEAU.get = async function (k) { lus.push(k); return vraiGet.call(this, k); };
  const dureeGardee = (morceau) => { const k = [...garde.keys()].find((c) => c.includes(morceau)); return k ? garde.get(k).headers.get("cache-control") : null; };
  try {
    // Images relayées par le site.
    let i = await site("/api/pal?id=SheepBall");
    verifie("image : source en panne, pas de 404 gardé", i.statut === 502 && garde.size === 0, [i.statut, [...garde.keys()]]);
    amont = () => new Response(new Uint8Array([1, 2, 3]), { headers: { "Content-Type": "image/webp" } });
    i = await site("/api/pal?id=SheepBall");
    verifie("image : servie dès que la source répond", i.statut === 200 && i.r.headers.get("content-type") === "image/webp", i.statut);
    amont = () => new Response("trop", { status: 429 });
    i = await site("/api/icone?nom=Chest");
    amont = () => new Response(new Uint8Array([1, 2, 3]), { headers: { "Content-Type": "image/png" } });
    const i2 = await site("/api/icone?nom=Chest");
    verifie("icône de bloc : refus de la source non gardé", i.statut === 502 && i2.statut === 200, [i.statut, i2.statut]);
    amont = () => new Response("", { status: 404 });
    i = await site("/api/pal?id=PalInconnu");
    const avant = appelsAmont;
    const i3 = await site("/api/pal?id=PalInconnu");
    verifie("image absente chez la source : 404 gardé (un seul appel)", i.statut === 404 && i3.statut === 404 && appelsAmont === avant, [i.statut, i3.statut, appelsAmont - avant]);

    // Minecraft : level.dat illisible un instant (objet rendu absent, puis remis).
    const cleNiveau = "survie/objets/" + f["world/level.dat"].h, niveau = objets.get(cleNiveau);
    objets.delete(cleNiveau);
    let l = await site("/api/joueurs?id=survie");
    verifie("monde lu à moitié : gardé une minute, pas une semaine", l.statut === 200 && l.j.monde === null && /max-age=60$/.test(dureeGardee("/public/joueurs/") || ""), [l.j && l.j.monde, dureeGardee("/public/joueurs/")]);
    objets.set(cleNiveau, niveau);
    garde.clear();
    l = await site("/api/joueurs?id=survie");
    verifie("monde lu en entier : gardé une semaine", l.j.monde && l.j.monde.version === "26.2" && /max-age=604800$/.test(dureeGardee("/public/joueurs/") || ""), [l.j && l.j.monde, dureeGardee("/public/joueurs/")]);

    // Palworld : Level.sav illisible, puis deux visiteurs en même temps.
    const pw = { "x-code": "PALW-ORLD-PALW" };
    const pp = await jeuAppel("/prendre", { methode: "POST", entetes: pw, corps: { machine: "pc-pal", pseudo: "Pal" } });
    const fp = { "Level.sav": await deposer("pal", "pas un monde"), "LevelMeta.sav": await deposer("pal", "meta") };
    const gp = await jeuAppel("/monde", { methode: "POST", entetes: pw, corps: { jeton: pp.j.jeton, base: 0, fichiers: fp } });
    verifie("(banc) génération Palworld publiée", gp.statut === 200 && gp.j.generation === 1, gp.j);
    garde.clear();
    l = await site("/api/joueurs?id=pal");
    verifie("Palworld illisible : erreur gardée une minute", l.statut === 200 && l.j.erreur === "lecture" && /max-age=60$/.test(dureeGardee("/public/joueurs/") || ""), [l.j, dureeGardee("/public/joueurs/")]);
    garde.clear();
    lus.length = 0;
    const [a, b] = await Promise.all([site("/api/joueurs?id=pal"), site("/api/joueur?id=pal&uuid=" + "0".repeat(32))]);
    const lectures = lus.filter((k) => k === "pal/objets/" + fp["Level.sav"].h).length;
    verifie("Palworld : deux demandes ensemble, une seule lecture du monde", a.statut === 200 && b.statut === 404 && lectures === 1, [a.statut, b.statut, lectures]);

    // Une lecture partagée qui ne revient jamais : chez Cloudflare, une demande coupée ne passe pas par son
    // « finally ». Cache vidé avant chaque demande, comme là où le Cache API ne garde rien.
    const cleSav = "pal/objets/" + fp["Level.sav"].h, getSuivi = SEAU.get;
    let signaler;
    const suspendue = new Promise((fini) => { signaler = fini; });
    SEAU.get = async function (k) {
      if (k !== cleSav || !signaler) return getSuivi.call(this, k);
      const dire = signaler; signaler = null; dire();
      return new Promise(() => {});
    };
    garde.clear();
    site("/api/joueurs?id=pal"); // A : jamais attendue, elle ne répondra pas
    await suspendue;
    garde.clear();
    // Les minuteries cent fois plus courtes, leurs durées additionnées.
    const minuterie = globalThis.setTimeout;
    let dureeB = 0;
    globalThis.setTimeout = (f, ms = 0, ...a) => { dureeB += ms; return minuterie(f, ms / 100, ...a); };
    const rb = await site("/api/joueurs?id=pal").finally(() => { globalThis.setTimeout = minuterie; });
    verifie("Palworld : lecture partagée qui ne revient pas, la demande suivante lit elle-même après l'attente", rb.statut === 200 && dureeB >= 19000 && dureeB < 30000, [rb.statut, dureeB]);
    garde.clear();
    const depart = Date.now();
    const rc = await site("/api/joueurs?id=pal");
    const dureeC = Date.now() - depart;
    verifie("Palworld : la lecture morte ne retient plus la demande d'après", rc.statut === 200 && dureeC < 5000, [rc.statut, dureeC]);
  } finally { globalThis.fetch = vraiFetch; SEAU.get = vraiGet; delete globalThis.caches; }
}
// Pas de relecture du manifeste par tuile, une empreinte (h) périmée n'est pas gardée, les défauts de cache
// comptent dans la limite des images, et la liste des générations n'est pas relue à chaque /api/serveur.
{
  const etat = (await site("/api/serveur?id=survie")).j.generation;
  const region = await deposer("survie", Buffer.alloc(8193));
  let g = await jeuAppel("/monde", { methode: "POST", entetes: mc, corps: { jeton, base: etat, fichiers: { ...f, "world/region/r.0.0.mca": region } } });
  verifie("(banc) génération avec une région", g.statut === 200 && g.j.generation === etat + 1, g.j);
  const c = await site("/api/carte?id=survie");
  const h = c.j && c.j.regions && c.j.regions.overworld && c.j.regions.overworld[0] && c.j.regions.overworld[0][2];
  verifie("(banc) la carte donne la région et son empreinte", h === region.h.slice(0, 16), c.j && c.j.regions);
  const garde = fauxCache();
  const vraiGet = SEAU.get, vraiList = SEAU.list;
  const lus = [], listes = [];
  SEAU.get = async function (k) { lus.push(k); return vraiGet.call(this, k); };
  SEAU.list = async function (o) { listes.push((o && o.prefix) || ""); return vraiList.call(this, o); };
  try {
    const adresse = (rx, hh) => "/api/tuile?id=survie&dim=overworld&rx=" + rx + "&rz=0&h=" + hh;
    let i = await site(adresse(0, h));
    verifie("tuile : image servie et gardée", i.statut === 200 && i.r.headers.get("content-type") === "image/png" && /immutable/.test(i.r.headers.get("cache-control")) && garde.size === 1, [i.statut, garde.size]);
    i = await site(adresse(0, "0".repeat(16)));
    verifie("tuile : empreinte inventée, image du moment mais rien de gardé", i.statut === 200 && !/immutable/.test(i.r.headers.get("cache-control") || "") && garde.size === 1, [i.statut, i.r.headers.get("cache-control"), garde.size]);
    await site(adresse(5, "1".repeat(16)));
    await site(adresse(6, "2".repeat(16)));
    const manifestes = lus.filter((k) => k === "survie/mondes/" + (etat + 1) + ".json").length;
    verifie("tuiles : le manifeste n'est lu qu'une fois", manifestes <= 1, manifestes);
    envSite.LIMITE_IMAGES = { limit: async () => ({ success: false }) };
    i = await site(adresse(7, "3".repeat(16)));
    const i2 = await site(adresse(0, h));
    delete envSite.LIMITE_IMAGES;
    verifie("tuile : un défaut de cache compte dans la limite des images", i.statut === 429 && i2.statut === 200, [i.statut, i2.statut]);
    listes.length = 0;
    let s1 = await site("/api/serveur?id=survie");
    const s2 = await site("/api/serveur?id=survie");
    const lectures = listes.filter((p) => p === "survie/mondes/").length;
    verifie("générations : la liste n'est lue qu'une fois pour deux appels", s1.j.generations.length === etat + 1 && s2.j.generations.length === etat + 1 && lectures === 1, [s1.j.generations.length, lectures]);
    g = await jeuAppel("/monde", { methode: "POST", entetes: mc, corps: { jeton, base: etat + 1, fichiers: f } });
    s1 = await site("/api/serveur?id=survie");
    verifie("générations : une nouvelle génération se voit tout de suite", g.j.generation === etat + 2 && s1.j.generations.length === etat + 2 && s1.j.generations[0].generation === etat + 2, [g.j, s1.j.generations.length]);
  } finally { SEAU.get = vraiGet; SEAU.list = vraiList; delete envSite.LIMITE_IMAGES; delete globalThis.caches; }
}

// ---------- installation guidée : l'accueil liste ses serveurs ----------
{
  envJeu.CLE_SITE = "cle-du-site";
  const guide = { ...envSite, SITE: "cloudex-web.cloudex-7f3k2p.workers.dev", DOMAINE: "", CLE_SITE: "cle-du-site" };
  const lire = async (chemin, env) => { const x = await SitePages.fetch(new Request("https://" + (env.SITE || "cloudex.exemple.fr") + chemin), env, { waitUntil() {} }); return { statut: x.status, t: await x.text(), r: x }; };
  await jeuAppel("/signal", { methode: "POST", entetes: mc, corps: { jeton, etat: "enligne", joueurs: ["$'$&$$"] } });
  let x = await lire("/survie", envSite);
  const etat = JSON.parse((/id="etatServeur">(.*?)<\/script>/.exec(x.t) || [0, "{}"])[1]);
  verifie("page d'un serveur : un pseudo avec « $ » reste tel quel, une seule fois", x.t.split("</html>").length === 2 && etat.hebergeur && etat.hebergeur.joueurs[0] === "$'$&$$", etat.hebergeur);
  x = await lire("/", guide);
  const j = JSON.parse(/id="etatServeurs">(.*?)<\/script>/.exec(x.t)[1]);
  const survie = j.serveurs.find((s) => s.id === "survie");
  verifie("installation guidée : l'accueil porte ses serveurs, sans le privé, le supprimé ni celui d'un jeu retiré", x.statut === 200 && j.serveurs.map((s) => s.id).sort().join() === "pal,survie", j.serveurs);
  verifie("installation guidée : nom, hôte et joueurs, sans l'adresse", survie.nom === "Survie Lagon" && !/exemple\.com|wdn/.test(JSON.stringify(j.serveurs)) && survie.hebergeur.pseudo === "Kenzo" && Array.isArray(survie.hebergeur.joueurs), survie);
  verifie("installation guidée : ni code, ni clé, ni identifiant de PC dans la liste", !/ABCD|secret|jeton|pc-hote/.test(JSON.stringify(j)), j);
  verifie("installation guidée : /api/serveurs rend la même liste", JSON.parse((await lire("/api/serveurs", guide)).t).serveurs.length === 2);
  verifie("installation guidée : le lien vers l'appli dit chez qui aller", (await lire("/survie", guide)).t.includes('encodeURIComponent(ID) + "@cloudex-7f3k2p"'));
  const sansSeau = { ...guide, SEAU: undefined };   // comme installation.json : le site n'y a pas de seau
  const zip = await SitePages.fetch(new Request("https://" + guide.SITE + "/telecharger", { method: "POST", body: JSON.stringify({ id: "survie", code: "ABCD-EFGH-JKMN" }) }), sansSeau, { waitUntil() {} });
  verifie("installation guidée : pas de Cloudex.zip servi par le site, et la landing renvoie à l'accueil", zip.status === 404 && (await lire("/presentation", sansSeau)).statut === 302, zip.status);
  // Le même site sur un domaine de la personne : l'appli de chez elle, et des liens qui restent sur ce nom.
  const domaine = await (await SitePages.fetch(new Request("https://cloudex.kenzo.fr/survie"), guide, { waitUntil() {} })).text();
  verifie("installation guidée, sur son domaine : liens sur ce nom, appli de la même installation",
    domaine.includes('href="https://cloudex.kenzo.fr/"') && !domaine.includes("workers.dev") && domaine.includes('+ "@cloudex-7f3k2p"') && (await lire("/survie", guide)).t.includes('href="https://cloudex-web.cloudex-7f3k2p.workers.dev/"'));
  const vraiCoord = envJeu.COORD;
  envJeu.COORD = { ...vraiCoord, get: (id) => { if (id === "pal") throw new Error("panne"); return vraiCoord.get(id); } };
  const pal = JSON.parse((await lire("/api/serveurs", guide)).t).serveurs.find((s) => s.id === "pal");
  envJeu.COORD = vraiCoord;
  verifie("installation guidée : un serveur illisible garde sa carte, sans état inventé", pal && pal.panne === true && !("hebergeur" in pal), pal);
  const faite = { ...envSite, SITE: "cloudex.exemple.fr", DOMAINE: "exemple.fr", CLE_SITE: "cle-du-site" };
  // Pages réglées une fois par isolat : une autre copie du module pour une autre installation.
  const { default: Autre } = await import(join(dossier, "site-pages.mjs") + "?autre");
  const chez = async (chemin) => { const y = await Autre.fetch(new Request("https://cloudex.exemple.fr" + chemin), faite, { waitUntil() {} }); return { statut: y.status, t: await y.text() }; };
  const inconnu = await chez("/");
  verifie("installation faite avec les scripts : l'accueil ne montre aucun serveur à un inconnu, et pas de liste publique", inconnu.t.includes("<body data-prive>") && inconnu.t.includes('href="/telecharger"') && !/"id":"(survie|pal|foret)"/.test(inconnu.t) && (await chez("/api/serveurs")).statut === 404, inconnu.t.slice(-300));
  verifie("installation faite avec les scripts : le lien vers l'appli ne change pas", (await chez("/survie")).t.includes('encodeURIComponent(ID) + ""'));
  // La fenêtre Cloudex qui a déjà les gros styles et scripts ne les reçoit plus : recollée, la page est celle d'une première visite.
  const servi = (chemin, noms, plus) => Autre.fetch(new Request("https://cloudex.exemple.fr" + chemin, { headers: { cookie: "a=1; cloudex-m=" + noms, ...plus } }), faite, { waitUntil() {} });
  const net = (h) => h.replace(/<script>(\(\(\) => \{\s*let rate|window\.chrome && window\.chrome\.webview && addEventListener)[^]*?<\/script>/g, "").replace(/ data-m="\w+"/g, "").replace(/"maintenant":\d+/, "");
  let tous = "";
  for (const chemin of ["/survie", "/entrer", "/"]) {
    const entiere = (await chez(chemin)).t, noms = [...entiere.matchAll(/ data-m="(\w+)"/g)].map((m) => m[1]).join("."), r = await servi(chemin, noms), connue = await r.text();
    let recollee = connue, permis = /style-src 'self' /.test(r.headers.get("Content-Security-Policy")) && !/public/.test(r.headers.get("Cache-Control"));
    for (const [balise, u, type, sri] of connue.matchAll(/<(?:script src|link rel="stylesheet" href)="(\/m\/\w+\.(js|css))" integrity="(\S+)">(?:<\/script>)?/g)) {
      const b = type === "js" ? "script" : "style", m = await servi(u, ""), x = await m.text();
      if (!/immutable/.test(m.headers.get("Cache-Control")) || sri !== "sha256-" + createHash("sha256").update(x).digest("base64")) permis = false;
      if (type === "js" && !r.headers.get("Content-Security-Policy").includes("'" + sri + "'")) permis = false;
      recollee = recollee.replace(balise, () => "<" + b + ">" + x + "</" + b + ">");
    }
    verifie("page " + chemin + " déjà vue : légère, la même une fois recollée, ses morceaux gardés et permis (gros <style> ou <script> sans attribut ni {{…}} : servirPage)", noms.includes(".") && connue.length < 45000 && net(recollee) === net(entiere) && permis, [noms, connue.length, entiere.length, permis]);
    verifie("page " + chemin + " rechargée : toujours entière, quoi que dise le cookie (secours sans boucle)", net(await (await servi(chemin, noms, { "cache-control": "max-age=0" })).text()) === net(entiere), noms);
    tous += noms + ".";
  }
  { const x = await (await servi("/utilitaire", tous)).text(); verifie("page /utilitaire : hors de la fenêtre Cloudex, jamais découpée", !/data-m=|\/m\/|cloudex-m/.test(x), x.length); }
  const perime = await servi("/m/0123456789ab.js", "");
  verifie("morceau d'une autre version : refusé, et ce refus n'est jamais gardé", perime.status === 404 && perime.headers.get("Cache-Control") === "no-store", perime.status);
  delete envJeu.CLE_SITE;
}
// ---------- l'adresse d'une page porte le nom du serveur ; un lien déjà envoyé marche toujours ----------
{
  const page = async (adresse) => { const m = /name="cloudex-serveur" content="([^"]*)"(?: data-adresse="([^"]*)")?/.exec((await SitePages.fetch(new Request("https://cloudex.exemple.fr/" + adresse), envSite, { waitUntil() {} }).then((r) => r.text()))) || []; return m[1] + " " + m[2]; };
  const admin = (corps) => jeuAppel("/admin/serveur", { methode: "POST", entetes: { "x-admin": "admin-test" }, corps });
  const vues = [await page("survie"), await page("survie-lagon"), await page("inconnu")];
  verifie("page ouverte par l'identifiant ou par le nom", vues.join() === "survie survie-lagon,survie survie-lagon,inconnu undefined", vues);
  const vole = await admin({ id: "survie-lagon", nom: "Autre", nouveau: true }), jumeau = await admin({ id: "jumeau", nom: "Survie Lagon", nouveau: true });
  verifie("un nouveau serveur ne prend pas la page d'un autre", vole.statut === 409 && jumeau.statut === 200 && await page("survie-lagon") === "survie survie-lagon" && await page("jumeau") === "jumeau jumeau", [vole, jumeau]);
  await admin({ id: "jumeau", nom: "Télécharger" }); await admin({ id: "survie", nom: "L’Île d’été" });
  const apres = [await page("survie-lagon"), await page("l-ile-d-ete"), await page("jumeau")];
  verifie("serveur renommé : l'ancienne page y mène encore ; un nom réservé au site ne sert pas", apres.join() === "survie l-ile-d-ete,survie l-ile-d-ete,jumeau jumeau", apres);
  await admin({ id: "jumeau", nom: "L’île d’été" }); await admin({ id: "neuf", nom: "Survie Lagon", nouveau: true });
  const gardees = [await page("l-ile-d-ete"), await page("survie-lagon"), await page("jumeau"), await page("neuf")];
  verifie("un nom repris par un autre serveur mène toujours au premier", gardees.join() === "survie l-ile-d-ete,survie l-ile-d-ete,jumeau jumeau,neuf neuf", gardees);
}

console.log(`\n${ok} réussis, ${ko} en échec`);
process.exit(ko ? 1 : 0);
