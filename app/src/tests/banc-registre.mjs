// Banc du registre et du ménage :
// - deux écritures du registre qui se croisent ne s'effacent pas l'une l'autre ;
// - le ménage n'efface pas un objet qu'une génération publiée pendant son passage vient de citer.
// Le faux bucket imite donc les empreintes (etag), l'écriture sous condition et les dates de dépôt.
// Usage : node --import ./app/src/tests/wasm-loader.mjs app/src/tests/banc-registre.mjs app/src/worker/cloudex-serveurs.js
import { AsyncLocalStorage } from "node:async_hooks";
import { gunzipSync, gzipSync } from "node:zlib";
import { createHash, randomBytes } from "node:crypto";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { pathToFileURL } from "node:url";
const [, , chemin] = process.argv;
const mod = await import(pathToFileURL(resolve(chemin)).href);
const W = mod.default, Coordinateur = mod.Coordinateur;

const objets = new Map();   // clé -> { v, etag, quand }
let numero = 0;
const tailleDe = (o) => o.taille || (o.v instanceof Uint8Array ? o.v.length : 1);
const SEAU = {
  avantLecture: null, avantListe: null,   // crochets du banc : (clé ou préfixe) => promesse
  async get(k) {
    if (this.avantLecture) await this.avantLecture(k);
    const o = objets.get(k);
    if (!o) return null;
    const texte = () => typeof o.v === "string" ? o.v : new TextDecoder().decode(o.v);
    return { key: k, etag: o.etag, size: tailleDe(o), customMetadata: o.meta, body: o.v instanceof Uint8Array ? new Response(o.v).body : o.v, async text() { return texte(); }, async json() { return JSON.parse(texte()); }, async arrayBuffer() { return o.v; } };
  },
  async head(k) { const o = objets.get(k); return o ? { key: k, etag: o.etag, size: tailleDe(o), customMetadata: o.meta } : null; },
  async put(k, v, options = {}) {
    const avant = objets.get(k), cond = options.onlyIf && options.onlyIf.etagMatches;
    if (options.onlyIf instanceof Headers && options.onlyIf.get("if-none-match") === "*" && avant) return null;
    if (cond && (!avant || avant.etag !== cond)) return null;   // comme R2 : rien d'écrit, null
    if (v instanceof ArrayBuffer || v instanceof ReadableStream) v = new Uint8Array(await new Response(v).arrayBuffer());
    const o = { v, etag: "e" + (++numero), quand: new Date(), meta: options.customMetadata };
    objets.set(k, o);
    return { key: k, etag: o.etag };
  },
  async delete(k) { for (const x of [].concat(k)) objets.delete(x); },
  async list({ prefix = "", delimiter } = {}) {
    if (this.avantListe) await this.avantListe(prefix);
    const cles = [...objets.keys()].filter((k) => k.startsWith(prefix));
    if (delimiter) return { objects: [], delimitedPrefixes: [...new Set(cles.map((k) => k.slice(0, k.indexOf(delimiter, prefix.length) + 1)).filter(Boolean))], truncated: false };
    return { objects: cles.map((key) => ({ key, size: tailleDe(objets.get(key)), uploaded: objets.get(key).quand, customMetadata: objets.get(key).meta })), truncated: false };
  },
};
const instances = new Map();
const env = { SEAU, ADMIN: "admin-test", DOMAINE: "exemple.fr", ZONE_DNS: "zone-essai", SITE: "https://cloudex.exemple.fr" };
// CALCUL_A_PART=1 : comme une installation guidée, les calculs passent par un Coordinateur à part.
if (process.env.CALCUL_A_PART) env.CALCUL_A_PART = "1";
env.COORD = { idFromName: (n) => n, get: (id) => {
  if (!instances.has(id)) { const st = new Map();
    instances.set(id, new Coordinateur({ storage: { get: async (k) => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } }, blockConcurrencyWhile: (f) => f() }, env)); }
  const o = instances.get(id); return { fetch: (r) => { const p = appels.run({ n: 0 }, async () => { const rep = await o.fetch(r); plusLongue = Math.max(plusLongue, appels.getStore().n); return rep; }); if (id.startsWith("calcul:menage:")) elagages.push(p.catch(() => {})); return p; } }; } };
// Les ménages lancés pendant une partie, que personne n'attend.
const elagages = [];
// Appels à R2 de la requête la plus gourmande (1 000 au plus en offre gratuite), comptés requête par requête.
const appels = new AsyncLocalStorage();
let plusLongue = 0;
for (const f of ["get", "head", "put", "delete", "list"]) { const vrai = SEAU[f]; SEAU[f] = function (...x) { const a = appels.getStore(); if (a) a.n++; return vrai.apply(this, x); }; }

let ok = 0, ko = 0;
const verifie = (nom, cond, detail) => { if (cond) { ok++; console.log("OK   ", nom); } else { ko++; console.log("ECHEC", nom, String(JSON.stringify(detail)).slice(0, 400)); } };
async function appel(chemin, { methode = "GET", entetes = {}, corps } = {}) {
  try {
    const r = await W.fetch(new Request("https://banc" + chemin, { method: methode, headers: { "content-type": "application/json", ...entetes }, body: corps ? JSON.stringify(corps) : undefined }), env, {});
    return { statut: r.status, j: await r.json().catch(() => null) };
  } catch (e) { return { statut: 500, j: { exception: String(e && e.message) } }; }
}
const admin = { "x-admin": "admin-test" };
const registre = () => JSON.parse(objets.get("registre/serveurs.json").v);
const menage = async () => { const attentes = []; await W.scheduled({}, env, { waitUntil: (p) => attentes.push(p) }); await Promise.all(attentes); };

// ---------------------------------------------------------------- registre
let r = await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "banc", nom: "Banc", nouveau: true } });
verifie("(banc) premier serveur créé", r.statut === 200 && !!registre().serveurs.banc, r);
const code = registre().serveurs.banc.code;

// Deux changements du registre lancés ensemble : chacun lit le registre avant que l'autre ait
// écrit (la première lecture attend la seconde, une demi-seconde au plus).
async function ensemble(un, deux) {
  let lectures = 0, lacher;
  const lues = new Promise((x) => { lacher = x; });
  SEAU.avantLecture = async (k) => {
    if (k !== "registre/serveurs.json" || lectures >= 2) return;
    if (++lectures >= 2) lacher();
    await Promise.race([lues, new Promise((x) => setTimeout(x, 500))]);
  };
  try {
    return await Promise.all([un, deux].map((corps) => appel("/admin/serveur", { methode: "POST", entetes: admin, corps })));
  } finally {
    SEAU.avantLecture = null;
  }
}
const [a, b] = await ensemble(
  { id: "aa1", nom: "Un", nouveau: true },
  { id: "bb2", nom: "Deux", nouveau: true });
let reg = registre();
verifie("deux créations ensemble : les deux serveurs sont au registre", a.statut === 200 && b.statut === 200 && !!reg.serveurs.aa1 && !!reg.serveurs.bb2 && !!reg.serveurs.banc, [a.statut, b.statut, Object.keys(reg.serveurs)]);

// Le même serveur changé des deux côtés : pas de fusion possible, la seconde écriture est refusée
// (409 « conflit »), la première reste.
const [c, d] = await ensemble(
  { id: "aa1", nom: "Un bis" },
  { id: "aa1", nom: "Un ter" });
reg = registre();
const statuts = [c.statut, d.statut].sort().join(",");
verifie("même serveur changé des deux côtés : une écriture passe, l'autre répond 409 conflit", statuts === "200,409" && [c, d].some((x) => x.j && x.j.erreur === "conflit") && /^Un (bis|ter)$/.test(reg.serveurs.aa1.nom), [c, d, reg.serveurs.aa1 && reg.serveurs.aa1.nom]);
r = await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "aa1", nom: "Un final" } });
verifie("après un conflit, l'écriture suivante passe", r.statut === 200 && registre().serveurs.aa1.nom === "Un final", r);
r = await appel("/serveur", { entetes: { "x-code": code } });
verifie("le code du premier serveur marche toujours", r.statut === 200 && r.j.nom === "Banc", r);

// Deux serveurs différents qui prennent ensemble le premier emplacement libre : chaque changement est
// bon seul, leur fusion ne l'est pas. Un seul passe.
env.CF_DNS = "jeton";
reg = registre();
reg.serveurs.aa1.dns = "aa1.exemple.fr"; reg.serveurs.bb2.dns = "bb2.exemple.fr";
await SEAU.put("registre/serveurs.json", JSON.stringify(reg));
const [e, f] = await ensemble(
  { id: "aa1", relais: "libre" },
  { id: "bb2", relais: "libre" });
reg = registre();
const sur = Object.keys(reg.serveurs).filter((i) => reg.serveurs[i].relais === "e1");
verifie("même emplacement pris des deux côtés : un seul l'a, l'autre répond 409 conflit",
  [e.statut, f.statut].sort().join(",") === "200,409" && [e, f].some((x) => x.j && x.j.erreur === "conflit") && sur.length === 1, [e, f, sur]);

// Un monde déjà enregistré ne devient pas un second serveur : Minecraft par son empreinte, Palworld par son dossier.
const creer = (corps) => appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { nouveau: true, ...corps } });
const origine = "ab".repeat(16), mondePal = "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5D";
r = await creer({ id: "imp1", nom: "Survie", origine });
verifie("monde Minecraft importé : créé", r.statut === 200 && registre().serveurs.imp1.origine === origine, r);
r = await creer({ id: "imp2", nom: "Survie 2", origine });
verifie("le même monde Minecraft une 2e fois : 409 avec le serveur qui l'a", r.statut === 409 && r.j.erreur === "monde-pris" && r.j.id === "imp1" && !registre().serveurs.imp2, r);
r = await creer({ id: "pal1", nom: "Ile", jeu: "palworld", palworld: { monde: mondePal } });
const palBis = await creer({ id: "pal2", nom: "Ile 2", jeu: "palworld", palworld: { monde: mondePal } });
verifie("le même monde Palworld une 2e fois : 409 aussi", r.statut === 200 && palBis.statut === 409 && palBis.j.id === "pal1", [r, palBis]);
r = await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "imp1", nom: "Survie bis" } });
verifie("le serveur importé se renomme et garde son empreinte", r.statut === 200 && registre().serveurs.imp1.origine === origine, r);

// ---------------------------------------------------------------- ménage
const sha = (c) => c.repeat(64);
const h1 = sha("1"), h2 = sha("2"), h3 = sha("3");
for (const h of [h1, h2, h3]) await SEAU.put("banc/objets/" + h, "x");
let p = await appel("/prendre", { methode: "POST", entetes: { "x-code": code }, corps: { machine: "pc", pseudo: "Hote" } });
const jeton = p.j.jeton;
r = await appel("/monde", { methode: "POST", entetes: { "x-code": code }, corps: { jeton, base: 0, fichiers: { "a.txt": { h: h1, t: 1 } } } });
verifie("(banc) génération 1 publiée", r.statut === 200 && r.j.generation === 1, r);
// Tous les objets ont plus de 24 h : h2 et h3 ne sont cités par aucune génération.
for (const [k, o] of objets) if (k.startsWith("banc/objets/")) o.quand = new Date(Date.now() - 3 * 86400000);
// Pendant le ménage, juste avant qu'il liste les objets : une génération 2 qui cite h2 est publiée.
let publie = null;
SEAU.avantListe = async (prefixe) => {
  if (prefixe !== "banc/objets/" || publie) return;
  publie = await appel("/monde", { methode: "POST", entetes: { "x-code": code }, corps: { jeton, base: 1, fichiers: { "a.txt": { h: h1, t: 1 }, "b.txt": { h: h2, t: 1 } } } });
};
await menage();
SEAU.avantListe = null;
verifie("(banc) génération 2 publiée pendant le ménage", publie && publie.statut === 200 && publie.j.generation === 2, publie);
verifie("ménage : l'objet cité par la génération publiée entre-temps est toujours là", objets.has("banc/objets/" + h2) && objets.has("banc/objets/" + h1), [...objets.keys()].filter((k) => k.startsWith("banc/objets/")));
await menage();
verifie("ménage suivant : l'objet que rien ne cite est effacé, les autres restent", !objets.has("banc/objets/" + h3) && objets.has("banc/objets/" + h2) && objets.has("banc/objets/" + h1), [...objets.keys()].filter((k) => k.startsWith("banc/objets/")));
// Tuiles de la carte (un cache) : celle d'une région qu'aucune génération gardée ne cite part, un jour
// après son dessin ; celle d'une région citée et une toute récente restent.
{
  const t = (h) => "banc/tuiles/v2/overworld/" + h + ".png", h4 = sha("4");
  for (const h of [h1, h3, h4]) await SEAU.put(t(h), "png");
  for (const h of [h1, h3]) objets.get(t(h)).quand = new Date(Date.now() - 2 * 86400000);
  await menage();
  verifie("ménage : tuile d'une région plus citée effacée, les autres restent", !objets.has(t(h3)) && objets.has(t(h1)) && objets.has(t(h4)),
    [...objets.keys()].filter((k) => k.startsWith("banc/tuiles/")));
}
// L'effacement par le Coordinateur ne se commande pas du dehors, même avec la clé d'admin.
const dehors = { generation: 2, majPersonnages: 0, cles: ["banc/objets/" + h1] };
r = await appel("/admin/menage", { methode: "POST", entetes: admin, corps: dehors });
const r2 = await appel("/admin/menage", { methode: "POST", entetes: { "x-code": code }, corps: dehors });
verifie("garde : /admin/menage n'est pas joignable du dehors (404 pour l'admin, 403 avec un code)", r.statut === 404 && r2.statut === 403 && objets.has("banc/objets/" + h1), [r, r2]);

// Version publiée d'un serveur : l'admin seul la change, jamais avec ce que le jeu écrit, et le ménage
// garde ses fichiers, même publiés pendant son passage.
{
  const joueur = { "x-code": code }, chez = { ...admin, "x-salon": "banc" };
  const [p1, p2, p3] = ["d", "e", "f"].map(sha);
  const vieux = async (h) => { await SEAU.put("banc/objets/" + h, "x"); objets.get("banc/objets/" + h).quand = new Date(Date.now() - 3 * 86400000); };
  await vieux(p1); await vieux(p2); await vieux(p3);
  const publier = (corps, entetes = chez) => appel("/publiee", { methode: "POST", entetes, corps });
  r = await publier({ fichiers: { "server.jar": { h: p1 } } }, joueur);
  verifie("publiée : refusée à un joueur", r.statut === 403 && !objets.has("banc/publiee.json"), r);
  const donnees = ["world/level.dat", "world_nether/x", "ops.json", "server.properties", "plugins/PVP/joueurs/a.json", "plugins/PVP/combats/2026-12.jsonl", "plugins/X/base.db"];
  r = await publier({ fichiers: Object.fromEntries(["server.jar", ...donnees].map((c) => [c, { h: p1 }])) });
  verifie("publiée : ce que le jeu écrit est refusé, fichier par fichier", r.statut === 400 && r.j.refuses.join() === donnees.join(), r);
  r = await publier({ fichiers: { "server.jar": { h: p1 }, "plugins/PVP-1.0.jar": { h: p2 }, "spigot.yml": { h: p1 } } });
  verifie("publiée : version 1", r.statut === 200 && r.j.version === 1 && !r.j.retires.length, r);
  await menage();
  verifie("ménage : les fichiers de la version publiée restent, celui que rien ne cite part", objets.has("banc/objets/" + p1) && objets.has("banc/objets/" + p2) && !objets.has("banc/objets/" + p3));
  await vieux(p3);
  SEAU.avantListe = async (prefixe) => {
    if (prefixe !== "banc/objets/") return;
    SEAU.avantListe = null;
    r = await publier({ fichiers: { "server.jar": { h: p1 }, "plugins/PVP-1.1.jar": { h: p3 } } });
  };
  await menage();
  verifie("ménage : un fichier publié pendant son passage reste", r.statut === 200 && r.j.version === 2 && objets.has("banc/objets/" + p3), r);
  verifie("publiée : l'ancien jar de plugins/ est à retirer, tel que publié, pas le réglage", r.j.retires.length === 1 && r.j.retires[0].chemin === "plugins/PVP-1.0.jar" && r.j.retires[0].h === p2, r);
  r = await publier({ fin: true });
  const lue = await appel("/publiee", { entetes: joueur });
  verifie("publiée : retirée, plus rien à poser ni à effacer", r.statut === 200 && lue.j.version === 3 && !Object.keys(lue.j.fichiers).length && !lue.j.retires.length, lue);
  r = await publier({ fichiers: { "plugins/PVP-1.2.jar": { h: p3 } } });
  verifie("publiée de nouveau : les jars d'avant sont quand même à retirer", r.j.retires.map((x) => x.chemin).join() === "plugins/PVP-1.0.jar,plugins/PVP-1.1.jar", r);
}

// Même chose pour l'appli : une version publiée pendant le ménage cite un objet ancien.
const hA = sha("a"), hB = sha("b"), hC = sha("c");
for (const h of [hA, hB, hC]) await SEAU.put("appli/objets/" + h, "x");
r = await appel("/appli", { methode: "POST", entetes: admin, corps: { fichiers: { "a.dll": { h: hA } } } });
verifie("(banc) version 1 de l'appli publiée", r.statut === 200 && r.j.version === 1, r);
for (const [k, o] of objets) if (k.startsWith("appli/objets/")) o.quand = new Date(Date.now() - 3 * 86400000);
let version2 = null;
SEAU.avantListe = async (prefixe) => {
  if (prefixe !== "appli/objets/" || version2) return;
  version2 = await appel("/appli", { methode: "POST", entetes: admin, corps: { fichiers: { "a.dll": { h: hA }, "b.dll": { h: hB } } } });
};
await menage();
SEAU.avantListe = null;
verifie("(banc) version 2 de l'appli publiée pendant le ménage", version2 && version2.statut === 200 && version2.j.version === 2, version2);
verifie("ménage : l'objet cité par la version publiée entre-temps est toujours là", objets.has("appli/objets/" + hB) && objets.has("appli/objets/" + hA), [...objets.keys()].filter((k) => k.startsWith("appli/objets/")));
await menage();
verifie("ménage suivant : l'objet de l'appli que rien ne cite est effacé, les autres restent", !objets.has("appli/objets/" + hC) && objets.has("appli/objets/" + hB) && objets.has("appli/objets/" + hA), [...objets.keys()].filter((k) => k.startsWith("appli/objets/")));

// Générations gardées : comptées en temps de jeu, et ce que /mondes montre survit au ménage qui suit.
{
  const maintenant = Date.now(), min = 60000, jour = 86400000;
  const poser = (n, quand, retour) => { const k = "garde/mondes/" + n + ".json"; objets.set(k, { v: '{"fichiers":{}}', etag: "g" + n, quand: new Date(quand), meta: retour ? { retour: "1" } : {} }); };
  for (let i = 0; i < 40; i++) poser(900 + i, maintenant - 3 * jour + i * 2 * min);     // il y a 3 jours
  for (let i = 0; i < 145; i++) poser(1000 + i, maintenant - jour - (144 - i) * 2 * min, i === 130);   // près de 5 h hier
  for (let i = 145; i < 150; i++) poser(1000 + i, maintenant - (149 - i) * 2 * min);       // relancé il y a 8 minutes
  const coord = env.COORD.get("garde"), numeros = () => [...objets.keys()].filter((k) => k.startsWith("garde/mondes/")).map((k) => parseInt(k.split("/").pop())).sort((a, b) => b - a);
  const vues = (await (await coord.fetch(new Request("https://coordinateur/mondes", { headers: { "x-salon": "garde" } }))).json()).generations.map((g) => g.generation);
  await menage();
  const restes = numeros(), trous = [...Array(149).keys()].map((i) => 1000 + i).filter((n) => !vues.some((v) => v <= n && n - v < (1149 - n <= 45 ? 15 : 60)));
  verifie("ménage : les 10 dernières minutes restent", [0, 1, 2, 3, 4].every((i) => restes.includes(1149 - i)), restes);
  verifie("ménage : relancer le lendemain laisse un point par demi-heure de jeu, puis un par 2 h", !trous.length && restes.length < 20, { trous, restes });
  verifie("ménage : le monde d'avant un retour en arrière reste", vues.includes(1129) && restes.includes(1129), restes);
  verifie("ménage : plus rien d'il y a 3 jours", !restes.some((n) => n < 1000), restes);
  // Une sauvegarde choisie, le serveur s'arrête et publie : elle est toujours là.
  for (let i = 150; i < 160; i++) poser(1000 + i, maintenant);
  for (const [k, o] of objets) if (k.startsWith("garde/")) o.quand = new Date(o.quand - 9 * min);
  await menage();
  verifie("ménage : une sauvegarde montrée dix envois plus tôt n'est pas partie", vues.every((n) => numeros().includes(n)), { vues, apres: numeros() });
  // La fin de la partie d'hier, montrée tout juste relancé.
  for (const k of [...objets.keys()]) if (k.startsWith("garde/")) objets.delete(k);
  for (let n = 1; n <= 42; n++) poser(n, n <= 40 ? maintenant - jour + n * 2 * min : maintenant - (43 - n) * 2 * min);
  const reprise = (await (await coord.fetch(new Request("https://coordinateur/mondes", { headers: { "x-salon": "garde" } }))).json()).generations.map((g) => g.generation);
  poser(43, maintenant);
  await menage();
  verifie("ménage : la fin de la partie d'hier, montrée, reste quand le serveur s'arrête", reprise.includes(40) && reprise.every((n) => numeros().includes(n)), { reprise, apres: numeros() });
}

// Place des serveurs (/admin/stockage) et « Retours en arrière » de chacun (/retours). Une génération par jour depuis 60
// jours, chacune avec un objet à elle, un objet commun à toutes, et une partie de 3 générations aujourd'hui.
{
  const jour = 86400000, midi = Math.floor(Date.now() / jour) * jour - jour / 2, h = (n) => String(n).padStart(64, "0"), id = "place";
  await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id, nom: "Place", nouveau: true } });
  const generation = (n, quand, objet) => {
    objets.set("place/mondes/" + n + ".json", { v: JSON.stringify({ fichiers: { a: { h: h(0) }, b: { h: h(objet) } } }), etag: "p" + n, quand: new Date(quand) });
    objets.set("place/objets/" + h(objet), { v: "x", etag: "o" + n, quand: new Date(quand), taille: 10 });
  };
  objets.set("place/objets/" + h(0), { v: "x", etag: "o", quand: new Date(midi - 60 * jour), taille: 1000 });
  const poser = () => { for (let j = 1; j <= 60; j++) generation(100 - j, midi - (j - 1) * jour, 100 - j); };
  poser();
  for (let i = 0; i < 3; i++) generation(500 + i, Date.now() - 1500000 - (3 - i) * 1000, 200);
  const code = registre().serveurs.place.code, chez = { ...admin, "x-salon": id };
  const choisir = async (retours, entetes = chez) => { const r = await appel("/retours", { methode: "POST", entetes, corps: { retours } }); await Promise.all(elagages); return r; };
  const restes = () => [...objets.keys()].filter((k) => k.startsWith("place/objets/")).length;
  const place = async (corps) => (await appel("/admin/stockage", { methode: corps ? "POST" : "GET", entetes: admin, corps })).j;
  const ages = (max) => [...Array(60).keys()].filter((j) => Date.now() - (midi - j * jour) <= max * jour).length;
  await choisir(30);
  let p = await place({}), s = p.serveurs.find((x) => x.id === id);
  verifie("place : le monde actuel à part, les versions selon le choix du serveur", s.retours === 30 && s.nom === "Place" && s.monde === 1010 && JSON.stringify(s.versions) === JSON.stringify({ 0: 0, 1: 0, 7: ages(7) * 10, 30: ages(30) * 10 }), s);
  let r = await choisir(7);
  verifie("retours : 7 jours choisis, les versions plus vieilles partent tout de suite", r.statut === 200 && r.j.retours === 7 && restes() === 2 + ages(7), [r, restes()]);
  const coord = env.COORD.get(id), vues = async () => (await (await coord.fetch(new Request("https://coordinateur/mondes", { headers: { "x-salon": id } }))).json()).generations.length;
  verifie("retours : l'appli ne propose que les versions gardées", await vues() === 3 + ages(7), await vues());
  r = await choisir(0);
  const prise = (pour) => appel("/prendre", { methode: "POST", entetes: chez, corps: { machine: "PC-1", pseudo: "Alex", pour } });
  const permise = await prise("sauvegardes");
  verifie("retours désactivés : rien à proposer, le monde reste, réparer ou reprendre une partie mise de côté se peut encore", r.j.retours === 0 && await vues() === 0 && permise.statut === 200 && permise.j.ok && restes() === 2, [r, permise, restes()]);
  verifie("retours : la place du serveur est recomptée tout de suite", (await place()).serveurs.find((x) => x.id === id).versions[30] === undefined, (await place()).serveurs);
  await choisir(1);
  await appel("/liberer", { methode: "POST", entetes: chez, corps: { jeton: permise.j.jeton } });
  r = await choisir(3);
  const sansDroit = await choisir(0, { "x-code": code });
  verifie("retours : un choix inconnu ou sans la permission des réglages ne change rien", r.statut === 400 && sansDroit.statut === 409 && sansDroit.j.refusDroit === "reglages" && registre().serveurs.place.retours === 1, [r, sansDroit]);
  objets.set("place/objets/" + h(999), { v: "x", etag: "n", quand: new Date(), taille: 500 });
  s = (await place({})).serveurs.find((x) => x.id === id);
  verifie("place : un objet que rien ne cite, trop récent pour partir, est compté en attente", s.attente === 500 && s.monde === 1010, s);
  // Une appli d'avant : le même nombre de jours pour tous les serveurs.
  SEAU.avantListe = async (prefixe) => { if (prefixe === "place/objets/") throw new Error("R2 en panne"); };
  p = await place({ jours: 14 });
  SEAU.avantListe = null;
  verifie("place : ménage en panne, le réglage vaut quand même et la réponse le dit", p.fini === false && p.jours === 30 && registre().garderJours === 14, p);
  r = await appel("/admin/stockage", { methode: "POST", entetes: admin, corps: { jours: 0 } });
  const r3 = await appel("/admin/stockage", { entetes: { "x-code": code } });
  verifie("place : 0 jour refusé, et rien sans la clé d'admin", r.statut === 400 && registre().garderJours === 14 && r3.statut === 403, [r, r3]);
}

// Une partie : les versions en trop et leurs objets partent pendant qu'elle dure, sans attendre la nuit ni un jour.
{
  await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "longue", nom: "Longue", nouveau: true } });
  const code = registre().serveurs.longue.code, ent = { "x-code": code }, h = (n) => String(7000 + n).padStart(64, "0");
  const { j: { jeton } } = await appel("/prendre", { methode: "POST", entetes: ent, corps: { machine: "PC-1", pseudo: "Alex" } });
  const la = (sorte) => [...objets.keys()].filter((k) => k.startsWith("longue/" + sorte + "/")).length;
  let r, plus = 0;
  for (let n = 1; n <= 30; n++) {
    await SEAU.put("longue/objets/" + h(n), "x");
    r = await appel("/monde", { methode: "POST", entetes: ent, corps: { jeton, base: n - 1, fichiers: { "world/level.dat": { h: h(n), t: 1 } } } });
    // Une génération toutes les 2 min.
    for (const [k, o] of objets) if (k.startsWith("longue/")) o.quand = new Date(o.quand - 120000);
    await Promise.all(elagages);
    plus = Math.max(plus, la("objets"));
  }
  await SEAU.put("longue/objets/" + h(99), "x");   // un envoi en cours, pas encore publié
  await appel("/liberer", { methode: "POST", entetes: ent, corps: { jeton } });
  await Promise.all(elagages);
  verifie("partie d'une heure : jamais plus de 25 versions gardées, 15 au plus à la fin", r.statut === 200 && plus <= 25 && la("mondes") <= 15, { plus, fin: la("mondes") });
  verifie("partie : les objets partent avec leurs versions, pas ceux d'un envoi en cours", la("objets") === la("mondes") + 1 && objets.has("longue/objets/" + h(99)) && objets.has("longue/objets/" + h(30)), { objets: la("objets"), mondes: la("mondes") });
}

// Anciennes versions gardées en différences : des parties, des nuits et des retours en arrière au hasard. Quoi qu'il arrive, chaque
// version gardée se relit à l'octet près, le monde actuel reste entier, et le tout pèse bien moins. Une fois suffit : ce calcul est toujours à part.
if (env.CALCUL_A_PART) {
  const S = 4096, empreinte = (o) => createHash("sha256").update(o).digest("hex"), min = 60000;
  // Le hasard est toujours le même, pour qu'un échec se rejoue.
  let graine = 7;
  const hasard = (n) => (graine = (graine * 48271) % 2147483647) % n;
  // Une région de 40 tronçons ; « jouer » en change deux.
  // Compressés comme par Java : le zlib de Node ne rend pas les mêmes octets.
  const { instance: { exports: zlib } } = await WebAssembly.instantiate(readFileSync(new URL("troncons.wasm", pathToFileURL(resolve(chemin)))));
  zlib.memory.grow(2);
  const compresses = new WeakMap();
  const compresser = (t) => {
    if (compresses.has(t)) return compresses.get(t);
    const p = zlib.__heap_base.value, m = new Uint8Array(zlib.memory.buffer);
    m.set(t, p);
    compresses.set(t, Buffer.from(m.slice(p + 65536, p + 65536 + zlib.compresser(p, t.length, p + 65536, 65536))));
    return compresses.get(t);
  };
  const troncons = () => Array.from({ length: 40 }, () => Buffer.concat([randomBytes(2600), Buffer.alloc(3000, 7)]));
  const region = (liste) => {
    const morceaux = [Buffer.alloc(2 * S)];
    let ou = 2;
    liste.forEach((t, i) => {
      const z = compresser(t), n = Math.ceil((z.length + 5) / S), b = Buffer.alloc(n * S);
      b.writeUInt32BE(z.length + 1); b[4] = 2; z.copy(b, 5);
      morceaux[0].writeUInt32BE(ou * 256 + n, 4 * i);
      morceaux.push(b); ou += n;
    });
    return Buffer.concat(morceaux);
  };
  let s = await creer({ id: "strates", nom: "Strates" }), generation = 0, jeton;
  const qui = { "x-code": s.j.code }, monde = [troncons(), troncons(), troncons()], publiees = new Map(), ranges = "strates/objets/";
  const publier = async (retour) => {
    const fichiers = retour || {};
    if (!retour) for (const [i, t] of monde.entries()) {
      const o = region(t), h = empreinte(o);
      if (!objets.has(ranges + h)) await SEAU.put(ranges + h, new Uint8Array(gzipSync(o, { level: 1 })));
      fichiers["world/region/r.0." + i + ".mca"] = { h, t: o.length };
    }
    // Deux minutes passent.
    for (const [k, o] of objets) if (k.startsWith("strates/")) o.quand = new Date(o.quand - 2 * min);
    const p = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton, base: generation, fichiers } });
    generation = p.j.generation;
    publiees.set(generation, fichiers);
    await Promise.all(elagages.splice(0));
    return p.statut === 200;
  };
  const gardees = () => [...objets.keys()].filter((k) => k.startsWith("strates/mondes/")).map((k) => parseInt(k.split("/").pop())).sort((a, b) => a - b);
  const casses = [], differences = () => [...objets.values()].filter((o) => o.meta && o.meta.base).length;
  const relire = async (quand) => {
    for (const h of new Set(gardees().flatMap((n) => Object.values(publiees.get(n)).map((f) => f.h)))) {
      const rep = await W.fetch(new Request("https://banc/objet/" + h, { headers: qui }), env, {});
      if (rep.status !== 200 || empreinte(gunzipSync(Buffer.from(await rep.arrayBuffer()))) !== h) casses.push(quand + " " + h.slice(0, 8) + " " + rep.status);
    }
  };
  const actuel = () => Object.values(publiees.get(generation)).every((f) => objets.has(ranges + f.h) && !(objets.get(ranges + f.h).meta || {}).base);
  const prendre = async (pour) => { jeton = (await appel("/prendre", { methode: "POST", entetes: { ...qui, ...admin }, corps: { machine: "pc", pseudo: "Hote", pour } })).j.jeton; };
  const liberer = () => appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton } });
  // Une réduction sur sept échoue : la chaîne qui en dépend ne doit pas s'allonger au-delà de ce qui se relit.
  const calcul = env.COORD.get("calcul:reduction:strates"), vrai = env.COORD.get;
  let tentees = 0;
  env.COORD.get = (id) => id === "calcul:reduction:strates" ? { fetch: (q) => /base=[0-9a-f]/.test(q.url) && ++tentees % 7 === 3 ? Promise.resolve(new Response('{"ok":false,"erreur":"occupe"}')) : calcul.fetch(q) } : vrai(id);
  let bien = true, entiers = true, enPartie = 0, plusProfond = 0;
  for (let soir = 0; soir < 5; soir++) {
    // Un soir sur deux commence par un retour à une version au hasard.
    if (soir % 2) {
      const n = gardees()[hasard(gardees().length - 1)];
      await prendre("sauvegardes");
      bien &&= await publier({ ...publiees.get(n) });
      entiers &&= actuel();
      await liberer();
    }
    await prendre("heberger");
    for (let tour = 0; tour < 45; tour++) {
      for (const [i, t] of monde.entries()) if (tour % (i + 1) === 0) for (let k = 0; k < 2; k++) { const c = hasard(40), neuf = Buffer.from(t[c]); randomBytes(100).copy(neuf, hasard(2500)); t[c] = neuf; }
      bien &&= await publier();
      if (tour % 22 === 21) await relire("soir " + soir + ", tour " + tour);
    }
    enPartie = Math.max(enPartie, differences());
    await liberer();
    if (soir % 2) for (const [k, o] of objets) if (k.startsWith("strates/")) o.quand = new Date(o.quand - 20 * 60 * min);
    await menage();
    entiers &&= actuel();
    await relire("nuit " + soir);
    for (const o of objets.values()) { let p = 0; for (let x = o; x && x.meta && x.meta.base; x = objets.get(ranges + x.meta.base)) p++; plusProfond = Math.max(plusProfond, p); }
  }
  env.COORD.get = vrai;
  await menage(); await menage();
  const versions = new Set(gardees().flatMap((n) => Object.values(publiees.get(n)).map((f) => f.h)));
  const poids = [...objets].filter(([k]) => k.startsWith(ranges)).reduce((n, [, o]) => n + tailleDe(o), 0), pleins = [...objets.entries()].filter(([k, o]) => k.startsWith(ranges) && !(o.meta && o.meta.base)).length;
  verifie("différences : (banc) toutes les générations publiées", bien && generation > 200, generation);
  verifie("différences : chaque version gardée se relit à l'octet près, en partie comme la nuit", !casses.length, casses.slice(0, 5));
  verifie("différences : il s'en fait pendant la partie, et à la suite", enPartie > 5 && plusProfond > 1, [enPartie, plusProfond]);
  verifie("différences : la nuit, seul le monde actuel reste entier, comme après un retour en arrière", entiers && pleins === 3 && versions.size > 12, [entiers, pleins, versions.size, poids]);

  // Deux ménages à la fois : celui qui a lu la liste avant que l'autre prenne une base ne l'efface pas.
  const coord = (chemin, corps) => env.COORD.get("strates").fetch(new Request("https://coordinateur" + chemin, { method: "POST", headers: { "x-salon": "strates" }, body: JSON.stringify(corps) })).then((x) => x.json());
  const repere = await (await env.COORD.get("strates").fetch(new Request("https://coordinateur/personnages", { headers: { "x-salon": "strates" } }))).json();
  const refuse = await coord("/admin/menage", { ...repere, reduit: repere.reduit - 1, cles: [ranges + "f".repeat(64)] });
  verifie("différences : un ménage qui en ignore une n'efface rien", repere.reduit > 0 && refuse.change === true && (await coord("/admin/menage", { ...repere, cles: [ranges + "f".repeat(64)] })).ok === true, [repere.reduit, refuse]);
  // Une base effacée à la main : ce qui en dépend manque aussi, et se répare par un envoi entier.
  const [cle, seule] = [...objets].find(([k, o]) => k.startsWith(ranges) && o.meta && o.meta.base), h = cle.slice(ranges.length), base = ranges + seule.meta.base, gardee = objets.get(base);
  const f = { "world/region/r.9.9.mca": { h, t: 1 } }, manques = async () => Object.keys((await appel("/monde/manques", { methode: "POST", entetes: qui, corps: { fichiers: f } })).j.manquants).length;
  const lue = Buffer.from(await (await W.fetch(new Request("https://banc/objet/" + h, { headers: qui }), env, {})).arrayBuffer()), avant = await manques();
  objets.delete(base);
  const sans = [await manques(), (await appel("/objet/" + h, { entetes: qui })).statut];
  objets.set(base, gardee);
  SEAU.avantLecture = async (k) => { if (k === base) throw new Error("R2 en panne"); };
  const panne = await W.fetch(new Request("https://banc/objet/" + h, { headers: qui }), env, {}).then((x) => x.status, () => 500);
  SEAU.avantLecture = null;
  verifie("différences : une panne de R2 n'est pas prise pour un fichier absent", panne >= 500, panne);
  objets.delete(base);
  const envoi = await W.fetch(new Request("https://banc/objet/" + h, { method: "PUT", headers: { ...qui, "x-sha256-gz": empreinte(lue) }, body: lue }), env, {});
  verifie("différences : sans sa base, une version manque ; envoyée entière, elle revient", avant === 0 && sans.join() === "1,404" && envoi.status === 200 && await manques() === 0, [avant, sans, envoi.status]);
  objets.set(base, gardee);
  env.SANS_DIFFERENCES = "1";
  await menage(); await menage();
  delete env.SANS_DIFFERENCES;
  await relire("rendues entières");
  const reste = [...versions].filter((v) => (objets.get(ranges + v).meta || {}).base);
  verifie("différences : le secret SANS_DIFFERENCES rend toutes les versions entières", !reste.length && !casses.length, [reste.length, casses]);
}

// Offre gratuite : dix heures de jeu à trois dans la journée, une génération toutes les 2 min. Le ménage tient
// dans les limites d'une requête, et aucune mort ne se perd.
if (env.CALCUL_A_PART) {
  await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "gros", nom: "Gros", nouveau: true } });
  const hier = Date.now() - 40 * 86400000, N = 300;
  for (let n = 1; n <= N; n++) {
    const fichiers = { "world/level.dat": { h: "0".repeat(64), t: 1 } };
    for (const j of [1, 2, 3]) {
      const texte = JSON.stringify({ stats: { "minecraft:custom": { "minecraft:deaths": n, "minecraft:play_time": n * j } } }), h = createHash("sha256").update(texte).digest("hex");
      await SEAU.put("gros/objets/" + h, new Uint8Array(gzipSync(texte)));
      objets.get("gros/objets/" + h).quand = new Date(hier + n * 120000);
      fichiers["world/stats/00000000-0000-0000-0000-00000000000" + j + ".json"] = { h, t: texte.length };
    }
    await SEAU.put("gros/mondes/" + n + ".json", JSON.stringify({ generation: n, fichiers }));
    objets.get("gros/mondes/" + n + ".json").quand = new Date(hier + n * 120000);
  }
  // Une panne pendant la lecture des morts : rien ne s'efface cette nuit-là.
  SEAU.avantLecture = async (k) => { if (k === "gros/mondes/100.json") throw new Error("R2 en panne"); };
  await menage().catch(() => {});
  SEAU.avantLecture = null;
  verifie("grosse journée : morts pas toutes lues, rien n'est effacé", [...objets.keys()].filter((k) => k.startsWith("gros/mondes/")).length === N);
  plusLongue = 0;
  await menage();
  const h1 = JSON.parse(objets.get("gros/morts.json").v), restes = (d) => [...objets.keys()].filter((k) => k.startsWith("gros/" + d + "/")).length;
  verifie("grosse journée : 1 000 appels à R2 au plus par requête", plusLongue <= 1000, plusLongue);
  verifie("grosse journée : toutes les morts sont lues avant d'effacer", h1.derniere === N && h1.morts.length === 3 * N, [h1.derniere, h1.morts.length]);
  verifie("grosse journée : les vieilles générations et leurs fichiers partent", restes("mondes") < 40 && restes("objets") < 120, [restes("mondes"), restes("objets")]);
}

// Les compteurs de chaque jour survivent au ménage et aux retours à une sauvegarde, dès le premier jour, quel que soit le choix « Retours en arrière ».
{
  await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "jours", nom: "Jours", nouveau: true } });
  await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "lagune", nom: "Lagune", jeu: "palworld", nouveau: true } });
  const reg = registre(); reg.serveurs.jours.retours = reg.serveurs.lagune.retours = 0; await SEAU.put("registre/serveurs.json", JSON.stringify(reg));
  const A = "aaaaaaaa-0000-4000-8000-000000000001", B = "aaaaaaaa-0000-4000-8000-000000000002", minuit = Math.floor(Date.now() / 86400000) * 86400000;
  const ranger = async (id, texte) => { const h = createHash("sha256").update(texte).digest("hex"); await SEAU.put(id + "/objets/" + h, new Uint8Array(gzipSync(texte))); return { h, t: texte.length }; };
  const envoyer = async (n, joursAvant, heure, joueurs, retour) => {
    const fichiers = { "world/level.dat": { h: "0".repeat(64), t: 1 }, "usercache.json": await ranger("jours", JSON.stringify([{ uuid: A, name: "Zoe" }])) };
    for (const [u, stats] of Object.entries(joueurs)) fichiers["world/players/stats/" + u + ".json"] = await ranger("jours", JSON.stringify({ stats }));
    await SEAU.put("jours/mondes/" + n + ".json", JSON.stringify({ generation: n, fichiers }), { customMetadata: retour ? { retour: "1" } : {} });
    objets.get("jours/mondes/" + n + ".json").quand = new Date(minuit - joursAvant * 86400000 + heure * 3600000);
  };
  const temps = (t, plus) => ({ "minecraft:custom": { "minecraft:play_time": t }, ...plus }), pierre = (n) => ({ "minecraft:mined": { "minecraft:stone": n } });
  await envoyer(1, 9, 20, { [A]: temps(10, pierre(5)) });
  await envoyer(2, 9, 23, { [A]: temps(20, pierre(9)) });
  await envoyer(3, 8, 2, { [A]: temps(30, pierre(9)), [B]: temps(7) });      // après minuit : encore la même soirée
  await envoyer(4, 7, 20, { [A]: temps(50, pierre(9)), [B]: temps(7) });
  await envoyer(5, 7, 21, { [A]: temps(10, pierre(5)) }, true);               // retour à la génération 1, d'avant B
  for (let n = 6; n < 12; n++) await envoyer(n, 7, 22, { [A]: temps(n * 10) });
  for (const n of [1, 2, 3]) { objets.set("lagune/mondes/" + n + ".json", { v: JSON.stringify({ generation: n, fichiers: { "Level.sav": { h: "9".repeat(64), t: 1 } } }), etag: "i" + n, quand: new Date(minuit - (10 - 3 * n) * 86400000) }); }
  for (let n = 4; n < 8; n++) objets.set("lagune/mondes/" + n + ".json", { v: "{}", etag: "i" + n, quand: new Date(minuit - 86400000 / 2 + n) });
  await menage();
  const lus = () => [...objets.keys()].filter((k) => k.startsWith("jours/releves/")).sort().map((k) => JSON.parse(objets.get(k).v)), tout = lus(), releves = tout.flatMap((m) => m.releves);
  verifie("relevés : un par jour de jeu, plus avant et après un retour", releves.map((x) => x.g + (x.r ? "r" : "")).join() === "3,4,5r,11", releves);
  const totaux = {}; for (const x of releves) for (const [u, k] of Object.entries(x.j)) Object.assign(totaux[u] = totaux[u] || {}, k);
  verifie("relevés : un joueur absent du monde où l'on revient n'y a plus rien", releves[2].j[B] === null, releves);
  verifie("relevés : tous les compteurs, pas seulement ceux de la page, et le pseudo", releves[0].j[A]["custom/play_time"] === 30 && releves[0].j[A]["mined/stone"] === 9 && releves[0].j[B]["custom/play_time"] === 7 && totaux[A]["custom/play_time"] === 110 && totaux[A]["mined/stone"] === 0 && tout[0].noms[A] === "Zoe", releves);
  const mondes = (id) => [...objets.keys()].filter((k) => k.startsWith(id + "/mondes/")).map((k) => parseInt(k.split("/").pop())).sort((x, y) => x - y).join();
  verifie("relevés : une fois relevées, les vieilles générations partent", mondes("jours") === "9,10,11", mondes("jours"));
  verifie("relevés : un monde illisible garde une génération par jour en attendant", mondes("lagune") === "1,2,3,5,6,7" && ![...objets.keys()].some((k) => k.startsWith("lagune/releves/")), mondes("lagune"));
  // Illisible depuis plus de 30 jours, puis un relevé qui plante : le ménage continue, sans perdre un jour à relever.
  for (const n of [1, 2]) objets.get("lagune/mondes/" + n + ".json").quand = new Date(minuit - (40 - n) * 86400000);
  await menage();
  verifie("relevés : rien n'est relevé deux fois", JSON.stringify(lus()) === JSON.stringify(tout), lus());
  verifie("relevés : un monde illisible depuis 30 jours n'est plus attendu", mondes("lagune") === "3,5,6,7", mondes("lagune"));
  SEAU.avantLecture = async (k) => { if (k.startsWith("jours/releves/")) throw new Error("illisible"); };
  await envoyer(12, 6, 20, { [A]: temps(200) }); await envoyer(13, 6, 21, { [A]: temps(210) }); for (let n = 14; n < 18; n++) await envoyer(n, 5, 20, { [A]: temps(220) });
  await menage();
  SEAU.avantLecture = null;
  verifie("relevés : en panne, ils n'arrêtent pas le ménage", mondes("jours") === "11,13,15,16,17", mondes("jours"));
}

// Serveur d'un jeu que Cloudex ne fait plus tourner, encore au registre : il compte comme supprimé, et rien
// de lui ne s'efface, pas même les personnages que seul le Coordinateur cite.
{
  const h = (n) => "ab" + String(n).padStart(62, "0"), vieux = new Date(Date.now() - 3 * 86400000);
  const avant = registre();
  avant.serveurs.foret = { nom: "La forêt", code: "PQRS-TUVW-XYZ2", jeu: "retire", maj: 1000 };
  await SEAU.put("registre/serveurs.json", JSON.stringify(avant));
  for (const n of [1, 2, 3]) objets.set("foret/objets/" + h(n), { v: "x", etag: "f" + n, quand: vieux });
  objets.set("foret/mondes/1.json", { v: JSON.stringify({ generation: 1, fichiers: { "monde/partie.zip": { h: h(1) } } }), etag: "f", quand: vieux });
  await env.COORD.get("foret").fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": "foret" } }));
  Object.assign(instances.get("foret").s, { generation: 1, personnages: { zoe: { pseudo: "Zoé", h: h(2), date: 1 } }, majPersonnages: 1 });
  // Un autre serveur change : le registre s'écrit, l'entrée retirée passe dans supprimes sans rien perdre.
  r = await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "banc", nom: "Banc" } });
  const apres = registre();
  verifie("jeu retiré : rangé avec les supprimés, code et nom gardés", r.statut === 200 && !apres.serveurs.foret && apres.supprimes.foret.code === "PQRS-TUVW-XYZ2" && apres.supprimes.foret.supprime === 1000, apres);
  r = await appel("/serveur", { entetes: { "x-code": "PQRS-TUVW-XYZ2" } });
  verifie("jeu retiré : son code répond « supprime », jamais un serveur Minecraft", r.statut === 401 && r.j.erreur === "supprime" && r.j.id === "foret", r);
  r = await appel("/admin/restaurer", { methode: "POST", entetes: admin, corps: { id: "foret" } });
  verifie("jeu retiré : ne se restaure pas", r.statut === 409 && r.j.erreur === "jeu" && !registre().serveurs.foret, r);
  await menage();
  verifie("jeu retiré : le ménage garde sa partie et ses personnages, pas le reste", objets.has("foret/mondes/1.json") && objets.has("foret/objets/" + h(1)) && objets.has("foret/objets/" + h(2)) && !objets.has("foret/objets/" + h(3)), [...objets.keys()].filter((k) => k.startsWith("foret/")));
}

// Fichiers effacés à la main dans R2 : vus, comptés, et chacun retrouvé dans la version la plus récente qui reste.
{
  const h = (n) => "cd" + String(n).padStart(62, "0"), poster = (chemin, corps, entetes) => appel(chemin, { methode: "POST", entetes, corps });
  const monde = (id, n, fichiers) => { const k = id + "/mondes/" + n + ".json";
    objets.set(k, { v: JSON.stringify({ generation: n, date: n * 1000, par: "Hote" + n, fichiers }), etag: id + n, quand: new Date(Date.now() - (10 - n) * 1000) });
    for (const f of Object.values(fichiers)) objets.set(id + "/objets/" + f.h, { v: "x", etag: "o", quand: new Date(Date.now() - 3 * 86400000) }); };
  const preparer = async (id, plus) => {
    const c = { "x-code": (await creer({ id, nom: id, ...plus })).j.code };
    await appel("/etat", { entetes: c });
    return { c, s: instances.get(id).s, manques: async () => (await appel("/etat", { entetes: c })).j.manques };
  };
  const f = (n) => ({ h: h(n), t: n });
  const { c, s, manques } = await preparer("abime");
  monde("abime", 1, { "world/a": f(1), "world/b": f(2), "world/c": f(3) });
  monde("abime", 2, { "world/a": f(4), "world/b": f(5), "world/c": f(3) });
  monde("abime", 3, { "world/a": f(6), "world/b": f(7), "world/c": f(8) });
  s.generation = 3;
  r = await poster("/monde/manques", {}, c);
  verifie("rien d'effacé : rien ne manque, /etat n'en parle pas", r.statut === 200 && r.j.manifeste && r.j.base.generation === 3 && !Object.keys(r.j.manquants).length && r.j.complete === null && !("manques" in (await appel("/etat", { entetes: c })).j), r);
  for (const n of [5, 6, 7]) objets.delete("abime/objets/" + h(n));
  r = await poster("/monde/manques", {}, c);
  verifie("objets effacés : la plus récente version qui reste de chacun, sinon une plus ancienne", JSON.stringify(r.j.manquants) === JSON.stringify({
    "world/a": { h: h(6), t: 6, ancienne: { ...f(4), generation: 2, date: 2000 } }, "world/b": { h: h(7), t: 7, ancienne: { ...f(2), generation: 1, date: 1000 } } }) && await manques() === 2, r);
  // L'hôte renvoie un objet entre la liste et la vérification : pas de faux manque.
  const lister = SEAU.list;
  SEAU.list = async function (o) { const l = await lister.call(this, o); if (o.prefix === "abime/objets/") objets.set("abime/objets/" + h(6), { v: "x", etag: "o", quand: new Date() }); return l; };
  r = await poster("/monde/manques", {}, c);
  SEAU.list = lister;
  verifie("objet revenu pendant le calcul : pas compté", Object.keys(r.j.manquants).join() === "world/b" && await manques() === 1, r);
  delete s.manques;
  await menage();
  verifie("ménage de nuit : le manque est noté", await manques() === 1, await manques());
  const { jeton } = (await poster("/prendre", { machine: "pc", pseudo: "Hote" }, c)).j;
  r = await poster("/monde", { jeton, base: 3, fichiers: { "world/a": f(6), "world/b": f(2), "world/c": f(8) } }, c);
  verifie("monde réparé et publié : plus rien ne manque", r.j.generation === 4 && !("manques" in r.j) && await manques() === undefined, r);
  await poster("/liberer", { jeton }, c);

  // Le manifeste courant : le monde repart de la génération d'avant, et le ménage n'efface pas ce qu'il citait.
  objets.set("abime/objets/" + h(50), { v: "x", etag: "o", quand: new Date(Date.now() - 3 * 86400000) });
  objets.delete("abime/mondes/4.json");
  await menage();
  verifie("manifeste effacé : noté par le ménage, et ses objets restent", await manques() === 1 && objets.has("abime/objets/" + h(50)));
  r = await poster("/monde/manques", {}, c);
  verifie("manifeste effacé : la génération d'avant sert de base", r.j.generation === 4 && r.j.manifeste === false && r.j.base.generation === 3 && r.j.base.par === "Hote3" && r.j.manquants["world/b"].ancienne.generation === 1 && await manques() === 1, r);
  r = await poster("/monde/manques", { fichiers: { "world/a": f(6), "world/b": f(99) } }, c);
  verifie("fichiers d'un PC : seulement ceux que le cloud n'a pas", Object.keys(r.j.manquants).join() === "world/b" && r.j.manquants["world/b"].ancienne.h === h(2), r);

  const pal = await preparer("ile", { jeu: "palworld" });
  for (const n of [1, 2, 3]) monde("ile", n, { "Level.sav": f(20 + n), "Players/A.sav": f(30 + n), "PalWorldSettings.ini": f(40 + n) });
  pal.s.generation = 3;
  objets.delete("ile/objets/" + h(33)); objets.delete("ile/objets/" + h(22)); objets.delete("ile/objets/" + h(41));
  r = await poster("/monde/manques", {}, pal.c);
  verifie("Palworld : la dernière partie entière, réglages à part", r.j.manquants["Players/A.sav"].ancienne.generation === 2 && r.j.complete.generation === 1 && r.j.complete.fichiers["Level.sav"].h === h(21), r);
}

// Registre effacé à la main : jamais pris pour une installation neuve, refait une seule fois.
{
  const avant = registre(), ile = avant.serveurs.ile, cles = () => [...objets.keys()].sort().join();
  const serveurs = [{ id: "banc", nom: "Banc", code: avant.serveurs.banc.code, adresses: {}, relais: null },
    { id: "ile", nom: "Ile", jeu: "palworld", code: ile.code + "@cloudex-7f3k2p", palworld: ile.palworld, adresses: { palworld: "ile.exemple.fr:19207" }, relais: { hote: null, service: "e7", java: 25607, bedrock: 19207 } }];
  const refaire = (corps) => appel("/admin/registre/refaire", { methode: "POST", entetes: admin, corps });
  r = await refaire({ serveurs });
  verifie("registre encore là : jamais refait", r.statut === 409 && r.j.erreur === "present" && !!registre().serveurs.abime, r);
  // Effacé entre la lecture et l'écriture d'une route : l'écriture n'en fait pas un registre à un seul serveur.
  const ecrire = SEAU.put;
  SEAU.put = async function (k, ...x) { if (k === "registre/serveurs.json") objets.delete(k); return ecrire.call(this, k, ...x); };
  r = await appel("/admin/serveur", { methode: "POST", entetes: admin, corps: { id: "banc", nom: "Autre" } });
  SEAU.put = ecrire;
  verifie("registre effacé pendant une écriture : 503, rien d'écrit", r.statut === 503 && r.j.erreur === "registre" && !objets.has("registre/serveurs.json"), r);
  const reponses = [await appel("/etat", { entetes: { "x-code": code } }), await appel("/admin/serveurs", { entetes: admin }), await creer({ id: "neuf", nom: "Neuf" }), await appel("/public/serveur?id=banc")];
  verifie("registre effacé : 503 à un code, à l'admin, à une création et au site", reponses.every((x) => x.statut === 503 && x.j.erreur === "registre") && !objets.has("registre/serveurs.json"), reponses);
  objets.set("banc/objets/" + sha("9"), { v: "x", etag: "o", quand: new Date(Date.now() - 3 * 86400000) });
  const la = cles();
  await menage();
  verifie("registre effacé : le ménage ne touche à rien", cles() === la);
  const faux = [await refaire({ serveurs: [] }), await refaire({ serveurs: [{ ...serveurs[0], code: "ABC" }] }), await refaire({ serveurs: [serveurs[0], { ...serveurs[1], code: serveurs[0].code }] }),
    await refaire({ serveurs: [{ ...serveurs[1], relais: { java: 1, bedrock: 2 } }] }), await appel("/admin/registre/refaire", { methode: "POST", entetes: { "x-code": code }, corps: { serveurs } })];
  verifie("registre refait : rien d'écrit avec une entrée fausse ou sans la clé d'admin", faux.slice(0, 4).every((x) => x.statut === 400) && faux[4].statut !== 200 && !objets.has("registre/serveurs.json"), faux);
  serveurs.push({ id: "nue", nom: "Nue", code: "NUEE-NUEE-NUEE", adresses: { java: "nue.exemple.fr" }, relais: null });
  const deux = await Promise.all([refaire({ serveurs, site: "jeux.exemple.fr" }), refaire({ serveurs })]);
  r = deux.find((x) => x.statut === 200);
  const reg = registre();
  verifie("registre refait : une seule des deux demandes passe", deux.map((x) => x.statut).sort().join() === "200,409", deux);
  verifie("registre refait : codes gardés, emplacement tiré des ports", r.j.serveurs === 3 && reg.serveurs.ile.relais === "e7" && reg.serveurs.ile.dns === "ile.exemple.fr" && r.j.domaines["exemple.fr"] === true
    && (await appel("/serveur", { entetes: { "x-code": ile.code } })).j.palworld.monde === ile.palworld.monde && (await appel("/serveur", { entetes: { "x-code": code } })).statut === 200, [r, reg]);
  verifie("registre refait : une adresse dont ce PC n'a plus les ports reprend un emplacement libre", reg.serveurs.nue.relais === "e1" && reg.serveurs.nue.dns === "nue.exemple.fr" && !reg.serveurs.banc.relais, reg);
  verifie("registre refait : les mondes que ce PC ne connaît pas sont gardés de côté", r.j.inconnus.includes("abime") && !!reg.supprimes.abime && !r.j.inconnus.includes("appli") && (await creer({ id: "abime", nom: "Abime" })).statut === 409, r);
  r = await appel("/admin/restaurer", { methode: "POST", entetes: admin, corps: { id: "abime" } });
  verifie("serveur mis de côté : restauré avec un code neuf", r.statut === 200 && /^.{4}-.{4}-.{4}$/.test(r.j.code), r);
  const lire = SEAU.get;
  SEAU.get = async () => { throw new Error("get: The specified bucket does not exist. (10006)"); };
  r = await appel("/admin/serveurs", { entetes: admin });
  SEAU.get = lire;
  verifie("bucket effacé : 503 seau", r.statut === 503 && r.j.erreur === "seau", r);
}

console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
