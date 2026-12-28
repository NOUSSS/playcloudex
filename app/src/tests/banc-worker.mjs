// Banc en mémoire pour le Worker cloudex-serveurs : R2 et Durable Objects factices, aucun réseau.
import { createHash, randomBytes } from "node:crypto";
import { syncBuiltinESMExports } from "node:module";
import zlib, { deflateRawSync, deflateSync, gunzipSync, gzipSync, inflateRawSync, inflateSync } from "node:zlib";
const [, , chemin] = process.argv;
const h = (c) => c.repeat(64);
const mod = await import(chemin);
const W = mod.default, Coordinateur = mod.Coordinateur;
const objets = new Map();
const SEAU = {
  async get(k) { if (!objets.has(k)) return null; const v = objets.get(k);
    return { body: v instanceof Uint8Array ? new Response(v).body : v, async text() { return typeof v === "string" ? v : new TextDecoder().decode(v); },
      async json() { return JSON.parse(await this.text()); }, async arrayBuffer() { return v; } }; },
  async head(k) { return objets.has(k) ? { key: k, size: 1 } : null; },
  async put(k, v) { objets.set(k, v instanceof ReadableStream ? new Uint8Array(await new Response(v).arrayBuffer()) : v); return { key: k }; },
  async delete(k) { for (const c of [].concat(k)) objets.delete(c); },
  async list({ prefix = "" } = {}) { return { objects: [...objets.keys()].filter(k => k.startsWith(prefix)).map(key => ({ key, uploaded: new Date() })), truncated: false }; },
};
const instances = new Map();
const env = { SEAU, ADMIN: "admin-test", DOMAINE: "exemple.fr", ZONE_DNS: "zone-essai", SITE: "https://cloudex.exemple.fr" };
// CALCUL_A_PART=1 : comme une installation guidée, les calculs passent par un Coordinateur à part.
if (process.env.CALCUL_A_PART) env.CALCUL_A_PART = "1";
const menages = [];   // lancés pendant une partie, que personne n'attend
env.COORD = {
  idFromName: (n) => n,
  get: (id) => { if (!instances.has(id)) { const st = new Map();
      const ctx = { storage: { get: async k => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } },
        blockConcurrencyWhile: f => f() };
      instances.set(id, new Coordinateur(ctx, env)); }
    const o = instances.get(id); return { fetch: (r) => { const p = o.fetch(r); if (id.startsWith("calcul:menage:")) menages.push(p.catch(() => {})); return p; } }; },
};
let ok = 0, ko = 0;
async function appel(chemin, { methode = "GET", entetes = {}, corps } = {}) {
  const r = await W.fetch(new Request("https://banc" + chemin, { method: methode, headers: { "content-type": "application/json", ...entetes },
    body: corps ? JSON.stringify(corps) : undefined }), env, {});
  return { statut: r.status, j: await r.json().catch(() => null) };
}
function verifie(nom, cond, detail) { if (cond) { ok++; console.log("OK  ", nom); } else { ko++; console.log("ECHEC", nom, JSON.stringify(detail)); } }

let r = await appel("/serveur");
verifie("sans clé : 401", r.statut === 401, r);
r = await appel("/serveur", { entetes: { "x-code": "inconnu" } });
verifie("un code sans aucun registre : 503, pas un code refusé", r.statut === 503 && r.j.erreur === "registre", r);
r = await appel("/admin/serveurs", { entetes: { "x-admin": "faux" } });
verifie("fausse clé admin : 401", r.statut === 401, r);
r = await appel("/admin/serveur", { methode: "POST", entetes: { "x-admin": "admin-test" }, corps: { id: "banc", nom: "Banc", nouveau: true } });
verifie("admin crée un serveur", r.statut === 200, r);
await appel("/admin/droits", { methode: "POST", entetes: { "x-admin": "admin-test" }, corps: { id: "banc", qui: "tous", droits: { reglages: true, sauvegardes: true, joueurs: true, console: true } } });
r = await appel("/serveur", { entetes: { "x-code": "inconnu" } });
verifie("code inconnu : 401 code", r.statut === 401 && r.j.erreur === "code", r);
r = await appel("/admin/serveurs", { entetes: { "x-admin": "admin-test" } });
const code = r.j && r.j.serveurs && r.j.serveurs.banc && r.j.serveurs.banc.code;
verifie("registre lisible par l'admin", r.statut === 200 && !!r.j.serveurs.banc, r.statut);
r = await appel("/serveur", { entetes: { "x-code": code.toLowerCase() + "@cloudex-7f3k2p" } });
verifie("code donné avec son installation (@…) : reconnu", r.statut === 200, r);
env.ADMIN_0123456789AB = "admin-autre-pc";
r = await appel("/admin/serveurs", { entetes: { "x-admin": "admin-autre-pc" } });
verifie("clé d'admin d'un second PC (installation guidée) : acceptée", r.statut === 200, r);
env.ADMIN_ABCDEF012345 = "admin-troisieme-pc";
r = await appel("/admin/cles", { entetes: { "x-admin": "admin-troisieme-pc", "x-pc": "PC-DE-L%C3%89A" } });
verifie("PC administrateurs : leur nom, celui qui demande en tête, jamais une clé", r.statut === 200 && r.j.admins.length === 2 && r.j.admins[0].ici && r.j.admins[0].nom === "PC-DE-LÉA" && r.j.admins[1].id === "0123456789AB" && r.j.admins[1].vu && !JSON.stringify(r.j).includes("admin-"), r.j);
delete env.ADMIN_ABCDEF012345;
const qui = { "x-code": code };
r = await appel("/serveur", { entetes: qui });
verifie("/serveur avec ses droits", r.statut === 200 && r.j.nom === "Banc", r);
r = await appel("/etat", { entetes: qui });
verifie("/etat : personne n'héberge", r.statut === 200 && r.j.hebergeur === null, r);
r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
const jeton = r.j && r.j.jeton;
verifie("pc-a prend le verrou", r.statut === 200 && !!jeton, r);
r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B" } });
verifie("pc-b refusé (occupé)", r.statut === 409 && r.j.occupe, r);
r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton, etat: "en-jeu", joueurs: ["A", "C"] } });
verifie("signal de l'hébergeur", r.statut === 200 && r.j.hebergeur.joueurs.length === 2, r);
// Avancement pendant le démarrage : vu par les autres (appli et page publique), puis effacé.
r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton, etat: "synchro", joueurs: [], avancement: { texte: "Récupération du monde " + "x".repeat(80), part: 145 } } });
verifie("avancement gardé, borné (texte 40, part 100)", r.statut === 200 && r.j.hebergeur.avancement && r.j.hebergeur.avancement.texte.length <= 40 && r.j.hebergeur.avancement.part === 100, r);
{ const p = await appel("/public/serveur?id=banc");
  verifie("page publique : avancement de l'hôte qui démarre", p.statut === 200 && p.j.hebergeur && p.j.hebergeur.avancement && p.j.hebergeur.avancement.part === 100, p); }
r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton, etat: "enligne", joueurs: [] } });
verifie("avancement effacé au signal suivant", r.statut === 200 && !r.j.hebergeur.avancement, r);
{ const p = await appel("/public/serveur?id=banc");
  verifie("page publique : pas d'avancement une fois en ligne", p.statut === 200 && p.j.hebergeur && !p.j.hebergeur.avancement, p); }
// Diagnostic de l'adresse chez l'hôte : vu par les autres (appli et page publique), puis effacé.
r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton, etat: "enligne", joueurs: [], souci: { code: "port", texte: "sa box bloque le port" + "x".repeat(200) } } });
verifie("souci de l'adresse gardé, borné (texte 120)", r.statut === 200 && r.j.hebergeur.souci && r.j.hebergeur.souci.code === "port" && r.j.hebergeur.souci.texte.length <= 120, r);
{ const p = await appel("/public/serveur?id=banc");
  verifie("page publique : souci de l'adresse", p.statut === 200 && p.j.hebergeur && p.j.hebergeur.souci && p.j.hebergeur.souci.code === "port", p); }
r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton, etat: "enligne", joueurs: [] } });
verifie("souci effacé au signal suivant", r.statut === 200 && !r.j.hebergeur.souci, r);

// Réglages changés pendant qu'un autre PC héberge : la demande passe à l'hôte par son signal, une fois.
const regler = (corps) => appel("/reglages", { methode: "POST", entetes: qui, corps });
const signaler = (plus) => appel("/signal", { methode: "POST", entetes: qui, corps: { jeton, etat: "enligne", joueurs: [], ...plus } });
r = await regler({ valeurs: { pvp: false } });
verifie("réglages : hôte avec une appli d'avant, refusé", r.statut === 409 && r.j.raison === "ancien", r);
const vifs = { valeurs: { pvp: true }, attente: {} };
r = await signaler({ reglages: vifs });
verifie("réglages du serveur en marche dans /etat", r.j.hebergeur.reglages.valeurs.pvp === true && !r.j.demandeReglages && !r.j.reglagesOuverts, r);
await regler({ regarde: true });
r = await regler({ pseudo: "B", valeurs: { pvp: false }, logo: "" });
const demande = r.j.n;
verifie("demande de réglages notée", r.statut === 200 && demande > 0, r);
r = await regler({ valeurs: { pvp: true } });
verifie("une seconde demande attend la réponse", r.statut === 409 && r.j.raison === "occupe", r);
r = await signaler({ reglages: vifs });
verifie("l'hôte reçoit la demande, et signale plus vite", r.j.reglagesOuverts === true && r.j.demandeReglages.n === demande && r.j.demandeReglages.valeurs.pvp === false && r.j.demandeReglages.logo === "", r);
r = await appel("/reglages?n=" + demande, { entetes: qui });
verifie("demande pas encore faite", r.statut === 200 && r.j.fait === null, r);
r = await signaler({ reglages: vifs, reglagesFaits: { n: demande, erreur: null, redemarrage: ["verifComptes"] } });
verifie("demande faite : plus redonnée à l'hôte", !r.j.demandeReglages, r);
r = await appel("/reglages?n=" + demande, { entetes: qui });
verifie("celui qui l'a faite sait ce qui attend un redémarrage", r.j.fait.erreur === null && r.j.fait.redemarrage[0] === "verifComptes", r);
r = await regler({ valeurs: { pvp: true } });
await regler({ annule: r.j.n });
r = await signaler({ reglages: vifs });
verifie("demande retirée : jamais donnée à l'hôte", !r.j.demandeReglages, r);
r = await regler({ valeurs: { pvp: true } });
await signaler({ reglages: vifs });
const donnee = r.j.n;
r = await regler({ annule: donnee });
await signaler({ reglages: vifs, reglagesFaits: { n: donnee, erreur: null } });
verifie("demande déjà donnée à l'hôte : ne se retire plus, sa réponse arrive", r.j.prise === true && (await appel("/reglages?n=" + donnee, { entetes: qui })).j.fait.erreur === null, r);
r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: "faux" } });
verifie("signal avec un faux jeton : perdu", r.statut === 409 && r.j.perdu, r);
r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton } });
r = await appel("/etat", { entetes: qui });
verifie("/etat : libre de nouveau", r.j && r.j.hebergeur === null, r);
// Générations du monde : une génération sans monde ne remplace jamais une génération qui en a un.
{
  for (const c of ["a", "b", "c"]) objets.set("banc/objets/" + h(c), "x");
  r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
  const j2 = r.j && r.j.jeton;
  r = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton: j2, base: 0, fichiers: { "server.properties": { h: h("a"), t: 1 }, "world/level.dat": { h: h("b"), t: 1 } } } });
  verifie("première génération publiée", r.statut === 200 && r.j.generation === 1, r);
  r = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton: j2, base: 1, fichiers: {} } });
  verifie("génération vide refusée", r.statut === 400 && r.j.erreur === "monde-absent", r);
  r = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton: j2, base: 1, fichiers: { "server.properties": { h: h("a"), t: 1 } } } });
  verifie("génération sans monde refusée", r.statut === 400 && r.j.erreur === "monde-absent", r);
  r = await appel("/etat", { entetes: qui });
  verifie("le monde du cloud n'a pas bougé", r.j && r.j.generation === 1, r);
  r = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton: j2, base: 1, fichiers: { "server.properties": { h: h("a"), t: 1 }, "world/level.dat": { h: h("c"), t: 1 } } } });
  verifie("génération suivante avec monde acceptée", r.statut === 200 && r.j.generation === 2, r);
  r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: j2 } });
  verifie("libérer après publication", r.statut === 200, r);
}
// Tuiles de la carte dessinées d'avance (/tuiles/preparer) : les régions qu'une appli vient de publier.
{
  // Une région d'un seul morceau, trafiqué (deux sections à quatre milliards de blocs l'une de l'autre) : la tuile est dessinée
  // quand même.
  const region = new Uint8Array(8192 + 4096), dv = new DataView(region.buffer);
  const nom = (t) => [t.length >> 8, t.length & 255, ...Buffer.from(t)], pierre = [10, ...nom("block_states"), 9, ...nom("palette"), 10, 0, 0, 0, 1, 8, ...nom("Name"), ...nom("minecraft:stone"), 0, 0];
  const nbt = deflateSync(new Uint8Array([10, 0, 0, 8, ...nom("Status"), ...nom("minecraft:full"), 9, ...nom("sections"), 10, 0, 0, 0, 2,
    ...[0x88, 0x78].flatMap((haut) => [3, ...nom("Y"), haut, 0, 0, 0, ...pierre, 0]), 0]));
  dv.setUint32(0, (2 << 8) | 1); dv.setUint32(8192, nbt.length + 1); region[8196] = 2; region.set(nbt, 8197);
  objets.set("banc/objets/" + h("d"), new Uint8Array(gzipSync(region)));
  r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
  const j3 = r.j && r.j.jeton;
  r = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton: j3, base: 2, fichiers: { "server.properties": { h: h("a"), t: 1 },
    "world/level.dat": { h: h("c"), t: 1 }, "world/region/r.0.0.mca": { h: h("d"), t: region.length } } } });
  verifie("(banc) génération avec une région publiée", r.statut === 200 && r.j.generation === 3, r);
  await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: j3 } });
  r = await appel("/tuiles/preparer", { methode: "POST", corps: { chemins: ["world/region/r.0.0.mca"] } });
  verifie("tuiles d'avance : refusé sans code", r.statut === 401, r);
  r = await appel("/tuiles/preparer", { methode: "POST", entetes: qui, corps: { chemins: ["world/region/r.0.0.mca", "world/region/r.5.5.mca", "../x", 3] } });
  verifie("tuiles d'avance : la région publiée est dessinée, les autres ignorées", r.statut === 200 && r.j.faites === 1 && r.j.restants.length === 0
    && objets.has("banc/tuiles/v2/overworld/" + h("d") + ".png")
    && ["1", "2"].every((n) => objets.has("banc/tuiles/vues/overworld/" + n + "/0.0.png")), r);
  r = await appel("/tuiles/preparer", { methode: "POST", entetes: qui, corps: { chemins: ["world/region/r.0.0.mca"] } });
  verifie("tuiles d'avance : déjà dessinée, rien à refaire", r.statut === 200 && r.j.faites === 0, r);
  const t = await W.fetch(new Request("https://banc/public/tuile?id=banc&dim=overworld&rx=0&rz=0"), env, {});
  const png = new Uint8Array(await t.arrayBuffer());
  verifie("la page reçoit la tuile dessinée d'avance", t.status === 200 && png[1] === 80 && png[2] === 78 && png[3] === 71, t.status);
}
// Pré-génération (Chunky) : un chunk du carré qui n'existait pas avant et où personne n'est passé
// reste masqué sur la carte ; les autres sont dessinés comme avant.
{
  const enc = new TextEncoder();
  const nbt = (racine) => {
    const o = [];
    const i16 = (v) => o.push((v >> 8) & 255, v & 255), i32 = (v) => o.push((v >>> 24) & 255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
    const chaine = (t) => { const b = enc.encode(t); i16(b.length); o.push(...b); };
    const TYPES = { b: 1, i: 3, l: 4, s: 8, L: 9, c: 10, A: 12 };
    const valeur = ([t, v, w]) => {
      if (t === "b") o.push(v & 255);
      else if (t === "i") i32(v);
      else if (t === "l") { i32(0); i32(v); }
      else if (t === "s") chaine(v);
      else if (t === "A") { i32(v.length); for (const x of v) { i32(Number(x >> 32n)); i32(Number(x & 0xffffffffn)); } }
      else if (t === "L") { o.push(TYPES[v]); i32(w.length); for (const e of w) valeur(e); }
      else if (t === "c") { for (const [k, e] of Object.entries(v)) { o.push(TYPES[e[0]]); chaine(k); valeur(e); } o.push(0); }
    };
    o.push(10); chaine(""); valeur(racine);
    return new Uint8Array(o);
  };
  const section = (y, bloc) => ["c", { Y: ["b", y], block_states: ["c", { palette: ["L", "c", [["c", { Name: ["s", "minecraft:" + bloc] }]]] }],
    biomes: ["c", { palette: ["L", "s", [["s", "minecraft:plains"]]] }] }];
  // haut : un monde de 512 blocs (mod de relief), dont les hauteurs (16 partout) tiennent sur 10 bits au lieu de 9.
  const morceau = (habite, haut) => nbt(["c", { Status: ["s", "minecraft:full"], InhabitedTime: ["l", habite], yPos: ["i", 0],
    sections: ["L", "c", haut ? [section(0, "stone"), section(31, "air")] : [section(0, "stone")]],
    ...(haut && { Heightmaps: ["c", { MOTION_BLOCKING: ["A", Array(43).fill([0, 1, 2, 3, 4, 5].reduce((t, i) => t | 16n << BigInt(i * 10), 0n))] }] }) }]);
  // k = cx + 32 * cz : 0 pré-généré jamais vu, 10 habité, 12 à côté du 10, 900 déjà là avant.
  const chunks = { 0: 0, 10: 120, 12: 0, 900: 0 };
  const blocs = Object.entries(chunks).map(([k, hab]) => [Number(k), deflateSync(morceau(hab, k === "900"))]);
  const secteurs = blocs.reduce((t, [, b]) => t + Math.ceil((b.length + 5) / 4096), 0);
  const region = new Uint8Array(8192 + secteurs * 4096), dv = new DataView(region.buffer);
  let secteur = 2;
  for (const [k, b] of blocs) {
    const n = Math.ceil((b.length + 5) / 4096);
    dv.setUint32(k * 4, (secteur << 8) | n);
    dv.setUint32(secteur * 4096, b.length + 1); region[secteur * 4096 + 4] = 2; region.set(b, secteur * 4096 + 5);
    secteur += n;
  }
  const avant = new Uint8Array(128); avant[900 >> 3] |= 1 << (900 & 7);
  const marque = { version: 1, centre: [0, 0], rayon: 3000, finie: false, avant: { "0.0": Buffer.from(avant).toString("base64") } };
  objets.set("banc/objets/" + h("e"), new Uint8Array(gzipSync(region)));
  objets.set("banc/objets/" + h("f"), new Uint8Array(gzipSync(enc.encode(JSON.stringify(marque)))));
  r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
  const j4 = r.j && r.j.jeton;
  r = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton: j4, base: 3, fichiers: { "server.properties": { h: h("a"), t: 1 },
    "world/level.dat": { h: h("c"), t: 1 }, "world/region/r.0.0.mca": { h: h("e"), t: region.length },
    "cloudex-pregeneration.json": { h: h("f"), t: 1 } } } });
  verifie("(banc) génération pré-générée publiée", r.statut === 200 && r.j.generation === 4, r);
  await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: j4 } });
  const t = await W.fetch(new Request("https://banc/public/tuile?id=banc&dim=overworld&rx=0&rz=0"), env, {});
  const png = new Uint8Array(await t.arrayBuffer());
  let idat = [], i = 8;
  while (i < png.length) {
    const n = (png[i] << 24 | png[i + 1] << 16 | png[i + 2] << 8 | png[i + 3]) >>> 0, type = String.fromCharCode(...png.subarray(i + 4, i + 8));
    if (type === "IDAT") idat.push(png.subarray(i + 8, i + 8 + n));
    i += 12 + n;
  }
  const brut = inflateSync(Buffer.concat(idat.map((x) => Buffer.from(x))));
  const alpha = (k) => { const x = (k & 31) * 16 + 8, z = (k >> 5) * 16 + 8; return brut[z * (512 * 4 + 1) + 1 + x * 4 + 3]; };
  verifie("carte : chunk pré-généré où personne n'est passé masqué", t.status === 200 && alpha(0) === 0, [t.status, alpha(0)]);
  verifie("carte : chunk habité dessiné, et son voisin à 2 chunks", alpha(10) === 255 && alpha(12) === 255, [alpha(10), alpha(12)]);
  verifie("carte : chunk qui existait avant la pré-génération dessiné", alpha(900) === 255, alpha(900));
  // Vues de loin : celles de la génération d'avant ne sont plus servies, l'empreinte donnée par la carte ouvre la neuve.
  const lire = async (chemin) => W.fetch(new Request("https://banc" + chemin), env, {});
  const carte = await (await lire("/public/carte?id=banc")).json();
  for (const n of ["1", "2"]) {
    const [[x, z, hv]] = carte.vues.overworld[n], vue = await lire("/public/tuile?id=banc&dim=overworld&n=" + n + "&rx=" + x + "&rz=" + z + "&h=" + hv);
    const o = new Uint8Array(await vue.arrayBuffer()), taille = new DataView(o.buffer).getUint32(33);
    const pix = inflateSync(o.subarray(41, 41 + taille)), a = (k) => pix[Math.floor((((k >> 5) * 16 + 8) / 4 ** n)) * 2049 + 1 + Math.floor((((k & 31) * 16 + 8) / 4 ** n)) * 4 + 3];
    verifie("carte : la vue " + n + " montre la région en petit, chunk masqué compris", vue.status === 200 && /immutable/.test(vue.headers.get("cache-control")) && a(0) === 0 && a(10) === 255 && a(900) === 255, [vue.status, a(0), a(10), a(900)]);
  }
  verifie("carte : un niveau inconnu est refusé", (await lire("/public/tuile?id=banc&dim=overworld&n=3&rx=0&rz=0")).status === 400);
}
// Repères (points d'intérêt entrés à la main)
r = await appel("/reperes", { methode: "POST", entetes: qui, corps: { id: "autre", action: "ajouter", repere: { nom: "x", type: "maison", dim: "overworld", x: 1, y: 2, z: 3 } } });
verifie("repère : mauvais serveur refusé", r.statut === 403, r);
r = await appel("/reperes", { methode: "POST", entetes: qui, corps: { id: "banc", action: "ajouter", repere: { nom: "Maison", type: "maison", dim: "overworld", x: 10, y: 64, z: -20 } } });
const idRep = r.j && r.j.reperes && r.j.reperes[0] && r.j.reperes[0].id;
verifie("repère ajouté", r.statut === 200 && !!idRep, r);
r = await appel("/reperes", { methode: "POST", entetes: qui, corps: { id: "banc", action: "ajouter", repere: { nom: "", type: "zzz", dim: "overworld", x: "a" } } });
verifie("repère invalide refusé", r.statut === 400, r);
r = await appel("/reperes", { methode: "POST", entetes: qui, corps: { id: "banc", action: "modifier", repere: { id: idRep, nom: "Base", type: "base", dim: "the_nether", x: 1, y: 70, z: -2 } } });
verifie("repère modifié", r.statut === 200 && r.j.reperes[0].nom === "Base" && r.j.reperes[0].dim === "the_nether", r);
r = await appel("/reperes", { methode: "POST", corps: { id: "banc", action: "supprimer", repere: { id: idRep } } });
verifie("repère sans code : 401", r.statut === 401, r);
r = await appel("/reperes", { methode: "POST", entetes: qui, corps: { id: "banc", action: "supprimer", repere: { id: idRep } } });
verifie("repère supprimé", r.statut === 200 && r.j.reperes.length === 0, r);
// Passage de main : un repreneur dont l'appli donne des nouvelles (battement) puis se tait disparaît
// de lui-même ; une appli d'avant, sans battement, reste candidate. L'horloge est avancée à la main.
{
  const vraie = Date.now;
  let avance = 0;
  Date.now = () => vraie() + avance;
  const plus = (secondes) => { avance += secondes * 1000; };
  try {
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
    const j3 = r.j && r.j.jeton;
    const signal = () => appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: j3, etat: "enligne", joueurs: [] } });
    const candidat = async () => { const e = await appel("/etat", { entetes: qui }); return e.j && e.j.hebergeur && e.j.hebergeur.passage && e.j.hebergeur.passage.candidat; };
    r = await appel("/passer", { methode: "POST", entetes: qui, corps: { jeton: j3, actif: true } });
    verifie("passage de main proposé", r.statut === 200 && r.j.hebergeur.passage && r.j.hebergeur.passage.candidat === null, r);
    r = await appel("/candidater", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B", precharge: true, battement: true } });
    verifie("pc-b se propose", r.statut === 200 && r.j.hebergeur.passage.candidat.machine === "pc-b", r);
    plus(40); await signal();
    r = await appel("/candidater", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B", maj: true, battement: true } });
    verifie("battement accepté", r.statut === 200, r);
    plus(40); await signal();
    let c = await candidat();
    verifie("repreneur qui donne des nouvelles : toujours candidat", !!c && c.machine === "pc-b", c);
    plus(70); await signal();
    c = await candidat();
    verifie("repreneur muet depuis plus d'une minute : retiré", c === null, c);
    r = await appel("/candidater", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B", maj: true, battement: true } });
    verifie("son battement tardif ne le réinscrit pas", r.statut === 409 && r.j.raison === "pas-candidat", r);
    r = await appel("/candidater", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B", precharge: true, battement: true } });
    verifie("il peut se proposer de nouveau", r.statut === 200 && r.j.hebergeur.passage.candidat.machine === "pc-b", r);
    plus(70);
    r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: j3, passer: true } });
    verifie("rien n'est réservé à un repreneur disparu", r.statut === 200 && r.j.reserve === null, r);

    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
    const j4 = r.j && r.j.jeton;
    await appel("/passer", { methode: "POST", entetes: qui, corps: { jeton: j4, actif: true } });
    r = await appel("/candidater", { methode: "POST", entetes: qui, corps: { machine: "pc-c", pseudo: "C", precharge: true } });
    verifie("pc-c (appli d'avant, sans battement) se propose", r.statut === 200, r);
    plus(150); await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: j4, etat: "enligne", joueurs: [] } });
    c = await candidat();
    verifie("sans battement : jamais retiré", !!c && c.machine === "pc-c", c);
    r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: j4, passer: true } });
    verifie("la place lui est réservée", r.statut === 200 && r.j.reserve && r.j.reserve.machine === "pc-c", r);
    r = await appel("/renoncer", { methode: "POST", entetes: qui, corps: { machine: "pc-c" } });
    verifie("pc-c renonce : plus de réserve", r.statut === 200 && r.j.reserve === null, r);

    // Hébergeur coupé : son verrou tombe au bout du bail, mais le cloud se souvient qu'il n'a pas envoyé son
    // monde, jusqu'à ce qu'il soit rattrapé.
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
    const j5 = r.j && r.j.jeton;
    await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: j5, etat: "enligne", joueurs: ["A"] } });
    plus(70);
    r = await appel("/public/serveur?id=banc");
    verifie("hôte muet depuis plus d'une minute : « muet » sur la page publique", r.statut === 200 && r.j.hebergeur && r.j.hebergeur.muet === true, r.j && r.j.hebergeur);
    plus(200);
    r = await appel("/etat", { entetes: qui });
    verifie("bail passé : verrou libéré et coupure retenue", !r.j.hebergeur && r.j.coupure && r.j.coupure.machine === "pc-a" && r.j.coupure.pseudo === "A", r.j);
    r = await appel("/public/serveur?id=banc");
    verifie("coupure sur la page publique, sans la machine", r.j.coupure && r.j.coupure.pseudo === "A" && !("machine" in r.j.coupure), r.j && r.j.coupure);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B", coupureConnue: true } });
    verifie("pc-b (appli à jour) doit confirmer", r.statut === 409 && r.j.refusCoupure === true && r.j.coupure && r.j.coupure.pseudo === "A", r);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A", ancien: j5 } });
    verifie("l'hôte coupé revient : il reprend, l'avertissement reste", r.statut === 200 && r.j.coupure && r.j.coupure.machine === "pc-a", r);
    plus(200);
    r = await appel("/etat", { entetes: qui });
    verifie("rattrapage interrompu (préparation) : coupure inchangée", !r.j.hebergeur && r.j.coupure && r.j.coupure.machine === "pc-a", r.j);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
    r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: r.j.jeton, ajour: true } });
    verifie("rattrapage fini (ajour) : plus d'avertissement", r.statut === 200 && r.j.coupure === null, r.j);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
    await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: r.j.jeton, etat: "enligne", joueurs: [] } });
    plus(200);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B" } });
    verifie("appli d'avant : passe sans confirmer", r.statut === 200, r);
    const jb = r.j.jeton;
    r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: jb, etat: "enligne", joueurs: [] } });
    verifie("son serveur tourne : l'avertissement tombe", r.statut === 200 && r.j.coupure === null, r.j);
    await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: jb } });
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
    plus(200);
    r = await appel("/etat", { entetes: qui });
    verifie("coupé pendant la préparation (rien lancé) : pas d'avertissement", !r.j.hebergeur && r.j.coupure === null, r.j);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-a", pseudo: "A" } });
    await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: r.j.jeton, etat: "enligne", joueurs: [] } });
    plus(200);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B", coupureConnue: true, malgreCoupure: true } });
    verifie("pc-b confirme : il prend la place", r.statut === 200 && r.j.coupure && r.j.coupure.pseudo === "A", r);
    r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: r.j.jeton } });
    verifie("pc-b annule avant de lancer : l'avertissement reste", r.statut === 200 && r.j.coupure && r.j.coupure.pseudo === "A", r.j);
    r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "B", coupureConnue: true, malgreCoupure: true } });
    await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: r.j.jeton, etat: "demarrage", joueurs: [] } });
    r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: r.j.jeton } });
    verifie("son serveur a démarré : l'avertissement tombe", r.statut === 200 && r.j.coupure === null, r.j);

    // Présences gardées pour de bon : qui a joué et hébergé, de quand à quand, à travers une panne du cloud.
    const rangees = () => Object.assign({ joueurs: [], hotes: [] }, ...[...objets].filter(([k]) => k.startsWith("banc/presences/")).map(([, v]) => JSON.parse(v)));
    const avantLa = rangees(), debut = Math.floor(Date.now() / 1000), prise = (await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-b", pseudo: "Hote" } })).j.jeton;
    const la = (etat, ...joueurs) => appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: prise, etat, joueurs } });
    await la("demarrage"); plus(60); await la("enligne", "Hote"); plus(20); await la("enligne", "Hote", "Zoe"); plus(100); await la("enligne", "Hote");
    plus(400); await appel("/etat", { entetes: qui });   // panne : la place tombe, puis il la retrouve
    await la("enligne", "Hote"); plus(20); await la("envoi");
    await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton: prise, raison: "arret" } });
    const neuves = (cle) => rangees()[cle].slice(avantLa[cle].length).map(([nom, a, d]) => [nom, Math.round((a - debut) / 10) * 10, Math.round((d - debut) / 10) * 10]);
    verifie("présences : arrivées et départs, sans trou pendant une panne", JSON.stringify(neuves("joueurs")) === JSON.stringify([["Zoe", 80, 180], ["Hote", 60, 180], ["Hote", 180, 600]]), neuves("joueurs"));
    verifie("présences : qui a hébergé", JSON.stringify(neuves("hotes")) === JSON.stringify([["Hote", 60, 180], ["Hote", 180, 600]]), neuves("hotes"));
  } finally { Date.now = vraie; }
}
// Envoi par différence (/objet/<sha>/difference) : le Worker refait une région depuis la version
// d'avant et les seuls secteurs changés, et ne range que ce dont le sha256 est le bon.
{
  const sha = (o) => createHash("sha256").update(o).digest("hex");
  const S = 4096;
  const empreintes = (o) => Buffer.concat(Array.from({ length: Math.ceil(o.length / S) }, (_, i) => createHash("sha256").update(o.subarray(i * S, (i + 1) * S)).digest().subarray(0, 8)));
  const morceaux = (o, liste) => { const t = Buffer.alloc(4 + 4 * liste.length); t.writeUInt32BE(liste.length, 0); liste.forEach((i, k) => t.writeUInt32BE(i, 4 + 4 * k));
    return gzipSync(Buffer.concat([t, ...liste.map((i) => o.subarray(i * S, (i + 1) * S))])); };
  const envoi = async (methode, cible, base, taille, corps) => {
    const rep = await W.fetch(new Request("https://banc/objet/" + cible + "/difference", { method: methode, body: corps,
      headers: { ...qui, "x-base": base, "x-taille": String(taille), "content-type": "application/octet-stream" } }), env, {});
    return { statut: rep.status, j: await rep.json().catch(() => null) };
  };
  const ancien = randomBytes(64 * S), hAncien = sha(ancien);
  // Nouvelle version : deux secteurs changés, deux ajoutés.
  const nouveau = Buffer.concat([ancien, randomBytes(2 * S)]); randomBytes(S).copy(nouveau, 3 * S); randomBytes(S).copy(nouveau, 10 * S);
  const hNouveau = sha(nouveau);
  r = await envoi("POST", hNouveau, hAncien, nouveau.length, empreintes(nouveau));
  verifie("différence : version d'avant absente → 404 base (l'appli envoie tout)", r.statut === 404 && r.j.erreur === "base", r);
  objets.set("banc/objets/" + hAncien, new Uint8Array(gzipSync(ancien)));
  r = await envoi("POST", hNouveau, hAncien, nouveau.length, empreintes(nouveau).subarray(8));
  verifie("différence : empreintes de la mauvaise longueur refusées", r.statut === 400, r);
  r = await envoi("POST", hNouveau, hAncien, nouveau.length, empreintes(nouveau));
  verifie("différence : seuls les secteurs changés ou ajoutés sont demandés", r.statut === 200 && JSON.stringify(r.j.manquants) === "[3,10,64,65]", r);
  const demandes = r.j.manquants;
  r = await envoi("PUT", hNouveau, hAncien, nouveau.length, morceaux(nouveau, [10, 3, 64, 65]));
  verifie("différence : secteurs dans le désordre refusés", r.statut === 400 && !objets.has("banc/objets/" + hNouveau), r);
  const faux = Buffer.from(nouveau); faux[10 * S] ^= 1;
  r = await envoi("PUT", hNouveau, hAncien, nouveau.length, morceaux(faux, demandes));
  verifie("différence : fichier refait au mauvais sha256 → 422, rien de rangé", r.statut === 422 && r.j.erreur === "difference" && !objets.has("banc/objets/" + hNouveau), r);
  r = await envoi("PUT", hNouveau, hAncien, nouveau.length, morceaux(nouveau, demandes));
  const range = objets.get("banc/objets/" + hNouveau);
  verifie("différence : région refaite, rangée en gzip comme un envoi entier", r.statut === 200 && r.j.secteurs === 4 && !!range && sha(gunzipSync(range)) === hNouveau, r);
  verifie("différence : la version d'avant n'a pas bougé", sha(gunzipSync(objets.get("banc/objets/" + hAncien))) === hAncien);
  r = await envoi("POST", hNouveau, hAncien, nouveau.length, empreintes(nouveau));
  verifie("différence : déjà dans le cloud → rien à envoyer", r.statut === 200 && r.j.deja === true, r);
  // L'envoi suivant de la même région (2 min plus tard) part de la version refaite : le Worker en
  // garde les empreintes et compare sans la relire dans R2, avec le même résultat.
  {
    const suivant = Buffer.from(nouveau); randomBytes(S).copy(suivant, 20 * S);
    const lus = [], lire = SEAU.get; SEAU.get = async (k) => { lus.push(k); return lire(k); };
    r = await envoi("POST", sha(suivant), hNouveau, suivant.length, empreintes(suivant));
    SEAU.get = lire;
    verifie("différence : version d'avant refaite ici → comparée sans relecture, bon secteur demandé",
      r.statut === 200 && JSON.stringify(r.j.manquants) === "[20]" && !lus.includes("banc/objets/" + hNouveau), [r, lus]);
    r = await envoi("PUT", sha(suivant), hNouveau, suivant.length, morceaux(suivant, [20]));
    verifie("différence : puis refaite et rangée", r.statut === 200 && sha(gunzipSync(objets.get("banc/objets/" + sha(suivant)))) === sha(suivant), r);
  }
  // Plus court que la version d'avant, dernier secteur incomplet.
  const court = Buffer.from(ancien.subarray(0, 10 * S + 100)); randomBytes(50).copy(court, 10 * S + 10);
  const hCourt = sha(court);
  r = await envoi("POST", hCourt, hAncien, court.length, empreintes(court));
  verifie("différence : fichier raccourci, seul le dernier bout est demandé", r.statut === 200 && JSON.stringify(r.j.manquants) === "[10]", r);
  r = await envoi("PUT", hCourt, hAncien, court.length, morceaux(court, [10]));
  verifie("différence : fichier raccourci refait", r.statut === 200 && sha(gunzipSync(objets.get("banc/objets/" + hCourt))) === hCourt, r);
  // Région pleine : ses tronçons sont déjà compressés, zlib ne doit pas les recompresser (gzipRegion) ; un autre lecteur
  // doit retrouver le même fichier. La version d'avant n'est demandée qu'une fois à R2.
  {
    const pleine = randomBytes(1100 * S); pleine.fill(0, 0, 2 * S);
    for (let i = 2; i < 1100; i += 3) pleine.fill(0, i * S + 1000, (i + (i % 2)) * S + 3000);
    const suite = Buffer.from(pleine); randomBytes(S).copy(suite, 500 * S);
    objets.set("banc/objets/" + sha(pleine), new Uint8Array(gzipSync(pleine)));
    const corps = morceaux(suite, [500]), { get, head } = SEAU, vrais = { gzipSync: zlib.gzipSync, deflateRawSync: zlib.deflateRawSync };
    let compresses = 0, demandes = 0;
    for (const n in vrais) zlib[n] = (o, ...x) => { compresses += o.length; return vrais[n](o, ...x); };
    syncBuiltinESMExports();
    SEAU.get = async (k) => { demandes += k.endsWith(sha(pleine)); return get(k); };
    SEAU.head = async (k) => { demandes += k.endsWith(sha(pleine)); return head(k); };
    r = await envoi("PUT", sha(suite), sha(pleine), suite.length, corps);
    Object.assign(zlib, vrais); syncBuiltinESMExports(); Object.assign(SEAU, { get, head });
    const g = objets.get("banc/objets/" + sha(suite));
    verifie("différence : région pleine refaite, son gzip se relit et reste réduit", r.statut === 200 && !!g && gunzipSync(g).equals(suite) && g.length < suite.length * 0.9, [r, g && g.length]);
    verifie("différence : région pleine rangée sans repasser ses tronçons dans zlib (ils sont déjà compressés : voir gzipRegion)", compresses < suite.length / 4, compresses + " octets compressés sur " + suite.length);
    verifie("différence : version d'avant demandée une seule fois à R2 (get dit déjà si elle manque)", demandes === 1, demandes);
  }
  r = await envoi("PUT", sha(Buffer.from("x")), hAncien, 1e9, morceaux(court, [10]));
  verifie("différence : taille hors bornes refusée", r.statut === 400, r);
  // Par la différence des tronçons (/objet/<sha>/troncons, regions.js).
  {
    const { difference } = await import(new URL("regions.js", new URL(chemin, "file:///")));
    const region = (graine) => { const r = Buffer.alloc(6 * S); for (let i = 0; i < 4; i++) { const z = deflateSync(Buffer.from("tronçon " + i + " " + "bloc ".repeat(500) + (i < 2 ? graine : ""))); r.writeUInt32BE((2 + i) << 8 | 1, 4 * i); r.writeUInt32BE(z.length + 1, (2 + i) * S); r[(2 + i) * S + 4] = 2; z.copy(r, (2 + i) * S + 5); } return r; };
    const vieille = region("a"), jouee = region("b"), cible = sha(jouee), cle = "banc/objets/" + cible;
    const troncons = (methode, corps, base = sha(vieille)) => W.fetch(new Request("https://banc/objet/" + cible + "/troncons", { method: methode, body: corps, headers: { ...qui, "x-base": base, "x-taille": String(jouee.length) } }), env, {});
    objets.set("banc/objets/" + sha(vieille), new Uint8Array(gzipSync(vieille)));
    const bonne = Buffer.from(difference(vieille, jouee)), ouverte = inflateRawSync(bonne), casse = [];
    // Un octet changé ne donne jamais une autre région que la bonne.
    const abimer = async (corps) => { const s = (await troncons("PUT", corps)).status, o = objets.get(cle); if (s === 200 ? sha(gunzipSync(o)) !== cible : s !== 400 && s !== 422 || o) casse.push(s); objets.delete(cle); return s; };
    let refus = 0;
    for (let k = 0; k < 300; k++) { const b = Buffer.from(ouverte); b[k % 2 ? 8 + k % 40 : (k * 7919) % b.length] ^= 1 + k % 255; refus += await abimer(deflateRawSync(b)) !== 200; }
    for (const b of [randomBytes(500), bonne.subarray(0, 40), Buffer.alloc(0)]) refus += await abimer(b) === 400;
    verifie("tronçons : une différence abîmée est refusée, rien de rangé (" + refus + " sur 303)", !casse.length && refus > 250, casse.slice(0, 5));
    verifie("tronçons : version d'avant ou région absente → 404 base", (await troncons("PUT", bonne, "0".repeat(64))).status === 404 && (await troncons("GET")).status === 404);
    objets.set(cle, new Uint8Array(gzipSync(jouee)));
    const rendue = await troncons("GET"), dif = Buffer.from(await rendue.arrayBuffer());
    verifie("tronçons : la différence se reçoit, bien plus petite", rendue.status === 200 && dif.equals(bonne) && dif.length < 200, [rendue.status, dif.length]);
    env.SANS_TRONCONS = "1";
    const coupes = await Promise.all([troncons("GET"), troncons("PUT", bonne)].map(async (x) => { const y = await x; return y.status + (await y.json()).erreur; }));
    delete env.SANS_TRONCONS;
    verifie("tronçons : le secret SANS_TRONCONS les coupe, comme un Worker d'avant", coupes.every((x) => x === "404route"), coupes);
  }
  // Plusieurs à la fois : deux reconstructions au plus, les autres refusées tout de suite (429, l'appli
  // réessaie), jamais mises en attente sur une autre requête (workerd les couperait). Puis tout repasse.
  const lot = Array.from({ length: 6 }, () => { const o = Buffer.from(ancien); randomBytes(S).copy(o, 7 * S); return o; });
  const lentGet = SEAU.get; SEAU.get = async (k) => { await new Promise((ok) => setTimeout(ok, 30)); return lentGet(k); };
  const reps = await Promise.all(lot.map((o) => envoi("PUT", sha(o), hAncien, o.length, morceaux(o, [7]))));
  SEAU.get = lentGet;
  const statuts = reps.map((x) => x.statut);
  verifie("différence : six de front, deux refaites et les autres refusées « occupe »", statuts.filter((x) => x === 200).length === 2
    && reps.every((x) => x.statut === 200 || (x.statut === 429 && x.j.erreur === "occupe")), statuts);
  const encore = [];
  for (const o of lot) encore.push((await envoi("PUT", sha(o), hAncien, o.length, morceaux(o, [7]))).statut);
  verifie("différence : les places se libèrent, chacune passe ensuite", encore.every((x) => x === 200) && lot.every((o) => objets.has("banc/objets/" + sha(o))), encore);
  const appli = await W.fetch(new Request("https://banc/objet/" + hNouveau + "/difference", { method: "POST", headers: { "x-admin": "admin-test", "x-salon": "appli", "x-base": hAncien, "x-taille": "1" }, body: "" }), env, {});
  verifie("différence : jamais pour les fichiers de l'appli", appli.status === 400, appli.status);
}
// Domaines reliés depuis l'appli : faux Cloudflare et faux deSEC. Un autre exemplaire du Worker, qui garde
// son registre en mémoire.
{
  const W2 = await import(chemin + "?domaines"), rangement = new Map(), objets2 = new Map(), coords = new Map();
  const seau = { async get(k) { return objets2.has(k) ? { text: async () => objets2.get(k), json: async () => JSON.parse(objets2.get(k)) } : null; }, async put(k, v) { objets2.set(k, v); return { key: k }; },
    async head() { return null; }, async delete(k) { objets2.delete(k); }, async list() { return { objects: [], truncated: false }; } };
  const e2 = { SEAU: seau, ADMIN: "admin-test" };
  e2.COORD = { idFromName: (n) => n, get: (id) => { if (!coords.has(id)) { const st = new Map(); rangement.set(id, st);
    coords.set(id, new W2.Coordinateur({ storage: { get: async (k) => structuredClone(st.get(k)), put: async (k, v) => { st.set(k, structuredClone(v)); }, delete: async (k) => st.delete(k),
      list: async ({ prefix }) => new Map([...st].filter(([k]) => k.startsWith(prefix))), setAlarm: async () => {} } }, e2)); }
    return { fetch: (r) => coords.get(id).fetch(r) }; } };
  const Z1 = "a".repeat(32), Z2 = "b".repeat(32), Z3 = "c".repeat(32), zones = { [Z1]: "exemple.fr", [Z2]: "kenzo-jeux.com", [Z3]: "ailleurs.fr" };
  const cf = { vivants: new Set(["r0"]), acces: new Set(), entrees: [], echanges: 0, n: 0 };
  const ds = { rrsets: [], ecritures: 0, jetons: new Set(["ds-bon"]) };
  const vraiFetch = globalThis.fetch;
  globalThis.fetch = async (url, o = {}) => {
    const u = new URL(url), rendre = (d, statut = 200) => new Response(JSON.stringify(d), { status: statut }), corps = o.body;
    if (u.pathname === "/oauth2/token") {
      const p = new URLSearchParams(corps), j = p.get("refresh_token");
      await new Promise((r) => setTimeout(r, 5));
      if (p.get("client_id") !== "client-essai" || !cf.vivants.delete(j)) { cf.vivants.clear(); cf.acces.clear(); return rendre({ error: "invalid_grant" }, 400); }
      const n = ++cf.echanges; cf.vivants.add("r" + n); cf.acces.add("a" + n);
      return rendre({ access_token: "a" + n, refresh_token: "r" + n, expires_in: 3600 });
    }
    if (u.host === "api.cloudflare.com") {
      if (cf.panne) return rendre({ success: false }, 502);
      const [, , , , zone, , id] = u.pathname.split("/"), jeton = o.headers.authorization.slice(7);
      if (!cf.acces.has(jeton)) return rendre({ success: false, errors: [{ code: 10000 }] }, 401);
      if (!zone) return rendre({ success: true, result: [Z1, Z2].filter((z) => zones[z] === u.searchParams.get("name")).map((id) => ({ id, name: zones[id] })) });
      if (![Z1, Z2].includes(zone)) return rendre({ success: false, errors: [{ code: 9109 }] }, 403);
      if (!u.pathname.includes("dns_records")) return rendre({ success: true, result: { name: zones[zone] } });
      let result = null;
      if (o.method === "GET") result = cf.entrees.filter((e) => e.zone === zone && (!u.searchParams.has("name") || e.name === u.searchParams.get("name")));
      else if (o.method === "POST") cf.entrees.push(result = { id: "e" + ++cf.n, zone, ...JSON.parse(corps) });
      else if (o.method === "PATCH") result = Object.assign(cf.entrees.find((x) => x.id === id), JSON.parse(corps));
      else cf.entrees.splice(cf.entrees.findIndex((x) => x.id === id), 1);
      return rendre({ success: true, result });
    }
    if (u.host === "desec.io") {
      if (!ds.jetons.has(o.headers.authorization.replace("Token ", ""))) return rendre({ detail: "Invalid token." }, 401);
      if (!u.pathname.startsWith("/api/v1/domains/kenzo.dedyn.io/")) return rendre({ detail: "Not found." }, 404);
      if (u.pathname.endsWith("kenzo.dedyn.io/")) return rendre({ name: "kenzo.dedyn.io", minimum_ttl: 900 });
      if (o.method === "GET") return rendre(ds.rrsets.filter((e) => e.subname === u.searchParams.get("subname")));
      ds.ecritures++;
      const lot = JSON.parse(corps);
      if (lot.some((e) => e.records.length && e.ttl < 900)) return rendre([{ ttl: ["Ensure this value is greater than or equal to 900."] }], 400);
      for (const e of lot) { ds.rrsets = ds.rrsets.filter((x) => x.subname !== e.subname || x.type !== e.type); if (e.records.length) ds.rrsets.push(e); }
      return rendre(lot);
    }
    throw new Error("appel imprévu : " + url);
  };
  const demande = async (chemin, corps, entetes = { "x-admin": "admin-test" }) => {
    const r = await W2.default.fetch(new Request("https://banc" + chemin, { method: corps ? "POST" : "GET", headers: { "content-type": "application/json", "cf-connecting-ip": "82.66.1.2", ...entetes },
      body: corps ? JSON.stringify(corps) : undefined }), e2, {});
    return { statut: r.status, j: await r.json() };
  };
  const creer = (id, plus) => demande("/admin/serveur", { id, nom: id, nouveau: true, dns: id, relais: "libre", ...plus });
  const relier = (domaine, zone, jeton) => demande("/admin/domaine", { domaine, chez: zone ? "cloudflare" : "desec", zone, jeton, client: "client-essai" });
  try {
    let q = await creer("survie", {});
    verifie("domaines : aucun relié, pas d'adresse", q.j.erreur === "jeton-dns", q);
    q = await relier("exemple.fr", Z1);
    verifie("domaines : sans jeton, l'appli doit faire autoriser", q.statut === 409 && q.j.erreur === "connexion", q);
    q = await relier("ailleurs.fr", Z3, "r0");
    verifie("domaines : jeton qui n'ouvre pas ce domaine, refusé et pas gardé", q.j.erreur === "domaine-refus" && ![...rangement.get("#dns").keys()].length, q);
    q = await relier("exemple.fr", Z1, [...cf.vivants][0]);
    const q2 = await relier("kenzo-jeux.com", Z2);
    verifie("domaines : un domaine relié, puis un second du même compte sans rien redemander", q.j.ok && q2.j.ok, [q, q2]);
    q = await demande("/admin/domaines");
    verifie("domaines : la liste, dans l'ordre", JSON.stringify(q.j.domaines) === JSON.stringify([{ nom: "exemple.fr", chez: "cloudflare", perdu: false }, { nom: "kenzo-jeux.com", chez: "cloudflare", perdu: false }]), q);
    const registre = objets2.get("registre/serveurs.json");
    verifie("domaines : aucun jeton dans le registre", ![...cf.vivants, ...cf.acces].some((j) => registre.includes('"' + j + '"')) && registre.includes(Z2), registre);
    q = await creer("survie", { domaine: "kenzo-jeux.com" });
    const codeSurvie = { "x-code": q.j.code };
    q = await demande("/dns", {}, codeSurvie);
    const de = (n) => cf.entrees.find((e) => e.name === n);
    verifie("domaines : adresse écrite dans la zone choisie", q.j.ok && q.j.adresses.java === "survie.kenzo-jeux.com" && de("survie.kenzo-jeux.com").zone === Z2 && de("_minecraft._tcp.survie.kenzo-jeux.com").data.port === 25601, [q, cf.entrees]);
    q = await creer("creatif", {});
    verifie("domaines : sans choix, le premier", q.j.dns === "creatif.exemple.fr", q);
    q = await demande("/admin/serveur", { id: "survie", dns: "survie" });
    verifie("domaines : une adresse redemandée garde son domaine", q.j.dns === "survie.kenzo-jeux.com", q);
    q = await creer("pirate", { domaine: "autre.fr" });
    verifie("domaines : jamais un domaine pas relié", q.j.erreur === "jeton-dns", q);
    await demande("/admin/dns", { id: "creatif" });
    // Registre effacé : refait avec ce que l'appli a reçu de /serveur, chaque domaine retrouve son jeton.
    {
      const lire = () => JSON.parse(objets2.get("registre/serveurs.json")), avant = lire(), serveurs = [];
      for (const s of Object.values(avant.serveurs)) serveurs.push({ ...(await demande("/serveur", undefined, { "x-code": s.code })).j, code: s.code });
      serveurs.push({ ...serveurs[0], id: "perdu", code: "PERD-UPER-DU22", adresses: { java: "perdu.ailleurs.fr" }, relais: { java: 25650, bedrock: 19250 } });
      objets2.delete("registre/serveurs.json");
      q = await demande("/admin/registre/refaire", { serveurs, site: null });
      const apres = lire(), garde = (r, id) => [r.serveurs[id].dns, r.serveurs[id].relais, r.serveurs[id].code, r.serveurs[id].adresses];
      verifie("registre refait : domaines reliés avec le jeton gardé, celui qu'il n'ouvre pas est dit", q.statut === 200
        && JSON.stringify(q.j.domaines) === JSON.stringify({ "kenzo-jeux.com": true, "exemple.fr": true, "ailleurs.fr": false })
        && ["exemple.fr", "kenzo-jeux.com"].every((d) => JSON.stringify(apres.domaines[d]) === JSON.stringify(avant.domaines[d])), [q, avant.domaines, apres.domaines]);
      verifie("registre refait : adresse, emplacement et code de chaque serveur comme avant", ["survie", "creatif"].every((id) => JSON.stringify(garde(apres, id)) === JSON.stringify(garde(avant, id)))
        && (await demande("/dns", {}, codeSurvie)).j.ok, [avant.serveurs, apres.serveurs]);
      objets2.set("registre/serveurs.json", JSON.stringify(avant));
    }
    // Accès d'une heure expiré : deux demandes à la fois, un seul renouvellement.
    const st = rangement.get("#dns"), [cle] = [...st.keys()], avant = cf.echanges;
    st.set(cle, { ...st.get(cle), fin: 0 }); cf.acces.clear();
    const deux = await Promise.all(["survie", "creatif"].map((id) => demande("/admin/dns", { id })));
    verifie("domaines : accès expiré, renouvelé une seule fois", deux.every((x) => x.j.ok) && cf.echanges === avant + 1, [deux, cf.echanges - avant]);
    // Accès retiré par la personne : dit clairement, et un nouveau jeton remet tous ses domaines.
    st.set(cle, { ...st.get(cle), quand: 0 }); cf.acces.clear(); cf.vivants.clear();
    q = await demande("/admin/dns", { id: "survie" });
    verifie("domaines : accès retiré, dit avec le nom du domaine", !q.j.ok && /plus accès au domaine kenzo-jeux.com/.test(q.j.detail), q);
    q = await demande("/admin/domaines");
    verifie("domaines : marqués à relier de nouveau", q.j.domaines.every((d) => d.perdu), q);
    cf.vivants.add("r-neuf");
    q = await relier("exemple.fr", Z1, "r-neuf");
    const apres = await demande("/admin/domaines"), dns = await demande("/admin/dns", { id: "survie" });
    verifie("domaines : un seul nouvel accord remet les deux", q.j.ok && apres.j.domaines.every((d) => !d.perdu) && dns.j.ok, [q, apres, dns]);

    // Accès refusé avant son heure : renouvelé, la connexion n'est pas jetée.
    st.set([...st.keys()].at(-1), { ...st.get([...st.keys()].at(-1)), quand: 0 }); cf.acces.clear();
    q = await relier("kenzo-jeux.com", Z2);
    verifie("domaines : accès refusé avant l'heure, renouvelé sans rien perdre", q.j.ok && (await demande("/admin/domaines")).j.domaines.every((d) => !d.perdu), q);
    cf.vivants.add("r-panne"); cf.panne = true;
    q = await relier("exemple.fr", Z1, "r-panne");
    cf.panne = false;
    verifie("domaines : une panne de Cloudflare n'est pas un refus", q.j.erreur === "dns" && /502/.test(q.j.detail), q);

    // deSEC : adresse gratuite, TTL minimal du domaine, tout en un envoi.
    q = await relier("kenzo.dedyn.io", undefined, "ds-faux");
    verifie("deSEC : mauvais jeton refusé", q.j.erreur === "domaine-refus", q);
    q = await relier("kenzo.dedyn.io", undefined, "ds-bon");
    ds.rrsets.push({ subname: "blog", type: "A", ttl: 3600, records: ["1.2.3.4"] });
    q = await creer("blog", { domaine: "kenzo.dedyn.io" });
    verifie("deSEC : un nom déjà pris à la main est refusé", q.j.erreur === "dns-pris", q);
    q = await creer("potes", { domaine: "kenzo.dedyn.io" });
    const codePotes = { "x-code": q.j.code }, n = Number(q.j.relais.slice(1));
    q = await demande("/dns", {}, codePotes);
    const rr = (s, t) => ds.rrsets.find((e) => e.subname === s && e.type === t);
    verifie("deSEC : A garée et SRV, en un envoi", q.j.ok && ds.ecritures === 1 && rr("potes", "A").records[0] === "192.0.2.1" && rr("potes", "A").ttl === 900
      && rr("_minecraft._tcp.potes", "SRV").records[0] === `0 5 ${25600 + n} potes.kenzo.dedyn.io.`, [q, ds]);
    q = await creer("j-potes", { domaine: "kenzo.dedyn.io" });
    verifie("deSEC : « j-potes » est pris par l'IPv6 de « potes »", q.j.erreur === "dns-pris", q);
    q = await demande("/admin/dns", { id: "potes" });
    verifie("deSEC : rien à changer, rien d'écrit", q.j.ok && q.j.ecrites === 0 && ds.ecritures === 1, [q, ds.ecritures]);
    q = await creer("pal", { jeu: "palworld", domaine: "kenzo.dedyn.io" });
    const codePal = { "x-code": q.j.code }, port = 19200 + Number(q.j.relais.slice(1));
    const { jeton } = (await demande("/prendre", { machine: "pc", pseudo: "Kenzo" }, codePal)).j;
    q = await demande("/direct", { jeton, port, ip: "82.66.1.2", udp: true }, codePal);
    verifie("deSEC : l'adresse vise la box de l'hôte", q.j.direct === true && rr("pal", "A").records[0] === "82.66.1.2", [q, ds.rrsets]);
    await demande("/liberer", { jeton }, codePal);
    verifie("deSEC : à l'arrêt, garée", rr("pal", "A").records[0] === "192.0.2.1", ds.rrsets);
    q = await demande("/admin/supprimer", { id: "potes" });
    verifie("deSEC : serveur supprimé, ses entrées partent et pas les autres", q.j.ok && !rr("potes", "A") && !rr("_minecraft._tcp.potes", "SRV") && !!rr("blog", "A") && !!rr("pal", "A"), [q, ds.rrsets]);
    ds.jetons.clear();
    q = await demande("/admin/dns", { id: "pal" });
    const perdus = (await demande("/admin/domaines")).j.domaines.filter((d) => d.perdu).map((d) => d.nom);
    verifie("deSEC : jeton supprimé sur desec.io, à relier de nouveau", /plus accès/.test(q.j.detail) && perdus.join() === "kenzo.dedyn.io", [q, perdus]);
    q = await demande("/admin/supprimer", { id: "pal" });
    verifie("deSEC : domaine perdu, son serveur se supprime quand même", q.j.ok, q);
  } finally { globalThis.fetch = vraiFetch; }
}
// Serveur PvP : fiches et journal des combats au format du plugin (Fiche.java, Journal.java).
{
  await appel("/admin/serveur", { methode: "POST", entetes: { "x-admin": "admin-test" }, corps: { id: "pvp", nom: "PvP", nouveau: true, genre: "pvp" } });
  verifie("PvP créé par l'appli : reconnu avant sa première partie", (await appel("/public/serveur?id=pvp")).j.genre === "pvp");
  const c = { "x-code": (await appel("/admin/serveurs", { entetes: { "x-admin": "admin-test" } })).j.serveurs.pvp.code };
  const u = (n) => "00000000-0000-3000-8000-00000000000" + n, fichiers = {};
  const poser = (chemin, texte) => { const e = createHash("sha256").update(texte).digest("hex"); fichiers[chemin] = { h: e, t: texte.length }; objets.set("pvp/objets/" + e, new Uint8Array(gzipSync(Buffer.from(texte)))); };
  const j = (n, nom, plus) => ({ uuid: u(n), nom, tues: 1, morts: 0, coups: 20 * n, serie: n, critiques: 3, vie: 7.5, sac: ["0:IRON_SWORD:0 x1"], armure: [], ...plus });
  const equipe = (gagne, points, ...joueurs) => ({ nom: "Rouge", points, gagne, joueurs });
  const combat = (fin, plus) => JSON.stringify({ id: "a-1", fin, issue: "victoire", mode: "sumo", carte: "baratie", duree: 80, genre: "file", points: 3, manches: 4, ...plus });
  const fiche = (nom, sumo, plus) => JSON.stringify({ nom, ...plus, modes: { sumo }, kits: { sumo: "secret" }, demandes: true });
  poser("world/level.dat", "x");
  poser("plugins/PVP/joueurs/" + u(1) + ".json", fiche("Tom", { victoires: 2, defaites: 1, tues: 4, morts: 1, serie: 1, meilleureSerie: 2, elo: 1016, classes: 1 }, { global: 1029, classes: 3 }));
  poser("plugins/PVP/joueurs/" + u(2) + ".json", fiche("Kenzo", { victoires: 0, defaites: 2, tues: 1, morts: 4, serie: 0, meilleureSerie: 0, elo: 984, classes: 1 }));
  poser("plugins/PVP/joueurs/" + u(3) + ".json", fiche("Mae", { victoires: 1, defaites: 0, tues: 1, morts: 0, serie: 1, meilleureSerie: 1, elo: 1000, classes: 0 }));
  poser("plugins/PVP/combats/2026-11.jsonl", combat("2026-11-30T20:00:00Z", { equipes: [equipe(false, 1, j(2, "Kenzo", { eloAvant: 1000, elo: 984, tenu: 80 })), equipe(true, 3, j(1, "AncienNomDeTom", { eloAvant: 1000, elo: 1016 }))] }) + "\n");
  poser("plugins/PVP/combats/2026-12.jsonl", [
    combat("2026-12-01T20:00:00Z", { genre: "partie", points: 1, equipes: [{ ...equipe(false, 0, j(1, "Tom")), rang: 3 }, equipe(true, 1, j(3, "Mae")), { ...equipe(false, 0, j(2, "Kenzo", { tenu: 41 })), rang: 2 }, equipe(false, 0)] }),
    combat("2026-12-01T21:00:00Z", { genre: "libre", equipes: undefined, joueur: j(1, "Tom") }),
    combat("2026-12-01T22:00:00Z", { issue: "arret", equipes: [equipe(false, 0, j(1, "Tom")), equipe(false, 0, j(2, "Kenzo"))] }),
    combat("2026-12-01T19:00:00Z", { genre: "partie", mode: "skywars", issue: "egalite", equipes: [{ ...equipe(false, 0, j(1, "Tom")), rang: 3 }, equipe(false, 0, j(3, "Mae")), { ...equipe(false, 0, j(2, "Kenzo")), rang: 2 }] }),
    '{"id":"coupée'].join("\n"));
  poser("plugins/PVP/combats/2026-12.suite02.jsonl", combat("2026-12-02T20:00:00Z", { mode: "boxing", equipes: [equipe(true, 1, j(1, "Tom")), equipe(false, 0, j(3, "Mae"))] }) + "\n");
  const { jeton } = (await appel("/prendre", { methode: "POST", entetes: c, corps: { machine: "pc-a", pseudo: "A" } })).j;
  await appel("/monde", { methode: "POST", entetes: c, corps: { jeton, base: 0, fichiers } });
  verifie("PvP : la page publique sait que c'est un serveur de combats", (await appel("/public/serveur?id=pvp")).j.genre === "pvp" && !("genre" in (await appel("/public/serveur?id=banc")).j));
  let p = (await appel("/public/joueurs?id=pvp")).j;
  const [suite, chacun, egalite, duel] = p.pvp.combats, tom = p.joueurs.find((x) => x.nom === "Tom");
  verifie("PvP : combats du plus récent au plus ancien, sans passage libre, combat coupé ni ligne abîmée", p.pvp.total === 4 && p.pvp.parMode.sumo === 2 && p.pvp.combats.length === 4 && suite.m === "boxing", p.pvp);
  verifie("PvP : duel classé, score, gain et nom d'aujourd'hui", duel.g === 1 && duel.s.join() === "1,3" && duel.elo === 16 && duel.e[1][0].n === "Tom" && !("tenu" in duel.e[0][0]), duel);
  verifie("PvP : chacun pour soi, le gagnant contre les autres par rang, équipe vide oubliée", chacun.chacun && chacun.g === 0 && chacun.e[0][0].n === "Mae" && chacun.e[1].map((x) => x.n + (x.tenu || "")).join() === "Kenzo41,Tom" && !chacun.s, chacun);
  verifie("PvP : égalité à plusieurs, les survivants devant", egalite.g === null && egalite.e.flat().map((x) => x.n).join() === "Mae,Kenzo,Tom", egalite);
  verifie("PvP : bilans et face à face", tom.modes.sumo.v === 2 && tom.modes.sumo.elo === 1016 && tom.combo === 1 && tom.faces[u(2)].join() === "1,0", tom);
  verifie("PvP : ELO global, et rien pour une fiche d'avant", tom.elo === 1029 && tom.classes === 3 && p.joueurs.find((x) => x.nom === "Kenzo").classes === 0, p.joueurs);
  verifie("PvP : ni inventaire ni réglage d'un joueur", !/IRON_SWORD|secret/.test(JSON.stringify(p)));
  const registre = JSON.parse(objets.get("registre/serveurs.json"));   // réglé à la main, dans le registre
  registre.serveurs.pvp.joueursMasques = [u(2)];
  objets.set("registre/serveurs.json", JSON.stringify(registre));
  await appel("/admin/serveur", { methode: "POST", entetes: { "x-admin": "admin-test" }, corps: { id: "pvp", nom: "PvP" } });   // le registre gardé en mémoire est relu
  p = (await appel("/public/joueurs?id=pvp")).j;
  verifie("PvP : un joueur masqué n'apparaît dans aucun combat ni face à face", !JSON.stringify(p).includes(u(2)), p);
}
// Le cloud ou Internet en panne plus de 3 min : l'hôte garde sa place, sauf si quelqu'un l'a prise.
{
  const adm = { "x-admin": "admin-test", "x-salon": "panne" }, poster = (c, corps) => appel(c, { methode: "POST", entetes: adm, corps });
  await appel("/admin/serveur", { methode: "POST", entetes: adm, corps: { id: "panne", nom: "Panne", nouveau: true } });
  objets.set("panne/objets/" + "a".repeat(64), "x");
  const fichiers = { "world/level.dat": { h: "a".repeat(64), t: 1 } }, vraie = Date.now;
  let avance = 0;
  Date.now = () => vraie() + avance;
  try {
    const { jeton } = (await poster("/prendre", { machine: "pc-a", pseudo: "Tom" })).j;
    const signaler = () => poster("/signal", { jeton, etat: "enligne", joueurs: ["Tom"] });
    await signaler();
    await poster("/passer", { jeton, actif: true });
    avance += 10 * 60000;
    r = await appel("/etat", { entetes: adm });
    verifie("panne de 10 min : la place paraît libre", !r.j.hebergeur && r.j.coupure.pseudo === "Tom" && !JSON.stringify(r.j).includes(jeton), r);
    r = await signaler();
    verifie("panne finie, place libre : l'hôte la retrouve", r.statut === 200 && r.j.hebergeur.pseudo === "Tom" && !!r.j.hebergeur.passage && !r.j.coupure, r);
    avance += 10 * 60000;
    r = await poster("/monde", { jeton, base: 0, fichiers });
    const publies = JSON.parse(objets.get("panne/mondes/1.json")), nomme = async (chemin) => (await poster("/monde", { jeton, base: 1, fichiers: { ...fichiers, [chemin]: fichiers["world/level.dat"] } })).statut;
    const refuses = [await nomme("world./x"), await nomme("world/x "), await nomme("world/.. /x")];
    objets.set("panne/mondes/1.json", JSON.stringify({ ...publies, fichiers: { ...fichiers, "world/x.": fichiers["world/level.dat"] } }));
    verifie("nom fini par un point ou une espace : refusé, sauf celui d'un monde déjà publié", refuses.join() === "400,400,400" && await nomme("world/x.") === 200, refuses);
    verifie("panne finie pendant un envoi : le monde est pris", r.statut === 200 && r.j.generation === 1 && r.j.hebergeur.pseudo === "Tom", r);
    avance += 10 * 60000;
    const autre = (await poster("/prendre", { machine: "pc-b", pseudo: "Lina", coupureConnue: true, malgreCoupure: true })).j.jeton;
    r = await signaler();
    verifie("place prise pendant la panne : l'hôte d'avant l'a perdue", r.statut === 409 && r.j.perdu && r.j.hebergeur.pseudo === "Lina", r);
    await poster("/liberer", { jeton: autre });
    r = await signaler();
    verifie("place prise puis rendue : l'hôte d'avant ne revient pas", r.statut === 409 && r.j.perdu && !r.j.hebergeur, r);
  } finally { Date.now = vraie; }
}
// Logiciel d'un serveur (cloudex-mods.json, qui voyage avec le monde) : une appli d'avant lancerait Paper sur un monde
// Fabric et en perdrait les blocs.
{
  const adm = { "x-admin": "admin-test", "x-salon": "modde" }, sha = (o) => createHash("sha256").update(o).digest("hex");
  await appel("/admin/serveur", { methode: "POST", entetes: adm, corps: { id: "modde", nom: "Moddé", nouveau: true } });
  const mod = (n, plus) => ({ fichier: n + ".jar", projet: "AANobbMI", url: "https://cdn.modrinth.com/data/AANobbMI/versions/1.0/" + n + ".jar", sha1: "a".repeat(40), sha512: "b".repeat(128), taille: 10, joueurs: "requis", ...plus });
  let base = 0;
  const jouer = async (liste, etat) => {
    const p = (await appel("/prendre", { methode: "POST", entetes: adm, corps: { machine: "pc-a", pseudo: "Tom", sait: ["logiciel", "modpack"] } })).j, fichiers = {};
    const poser = (chemin, texte) => { const o = Buffer.from(texte), h = sha(o); objets.set("modde/objets/" + h, new Uint8Array(gzipSync(o))); fichiers[chemin] = { h, t: o.length }; };
    poser("world/level.dat", "monde");
    if (liste) poser("cloudex-mods.json", typeof liste === "string" ? liste : JSON.stringify(liste));
    if (etat) await appel("/signal", { methode: "POST", entetes: adm, corps: { jeton: p.jeton, etat } });
    const r = (await appel("/monde", { methode: "POST", entetes: adm, corps: { jeton: p.jeton, base, fichiers } })).j;
    base = r.generation;
    await appel("/liberer", { methode: "POST", entetes: adm, corps: { jeton: p.jeton } });
    return r.mods;
  };
  const vieille = async (sait) => { const r = await appel("/prendre", { methode: "POST", entetes: adm, corps: { machine: "pc-b", pseudo: "Lina", sait } }); if (r.j.jeton) await appel("/liberer", { methode: "POST", entetes: adm, corps: { jeton: r.j.jeton } }); return r; };
  const fabric = { logiciel: "fabric", minecraft: "26.3", chargeur: "0.20.1", mods: [mod("waystones"), mod("api", { joueurs: "option" }), mod("serveur", { joueurs: "non" }), mod("ailleurs", { url: "https://ailleurs.fr/x.jar" }), mod("detour", { url: "https://cdn.modrinth.com/data/AANobbMI/../P7dR8mSH/versions/abcdefgh/x.jar" }), mod("autre", { projet: "P7dR8mSH" }), mod("../../x")] };
  let m = await jouer({ logiciel: "paper", minecraft: "26.3", mods: [mod("voix", { joueurs: "option" })] });
  verifie("mods : un serveur Paper reste ouvert à toutes les applis", m.logiciel === "paper" && m.pack === 0 && !!(await vieille()).j.jeton, m);
  m = await jouer(fabric);
  let r = await vieille();
  verifie("mods : une appli d'avant ne peut pas héberger un serveur Fabric", m.logiciel === "fabric" && r.statut === 409 && !r.j.jeton && /à jour/.test(r.j.reserve.pseudo), r);
  const pack = (await appel("/public/pack?id=modde")).j;
  verifie("mods : le pack n'a que ce qui sert aux joueurs, chez Modrinth", pack.pack.map((x) => x.chemin).join() === "mods/waystones.jar,mods/api.jar" && pack.chargeur === "0.20.1", pack);
  const modpack = { projet: "5FFgwNNP", version: "YQpPe5Iu", numero: "1.8.4", titre: "Cobblemon", url: "https://cdn.modrinth.com/data/5FFgwNNP/versions/YQpPe5Iu/c.mrpack", sha512: "c".repeat(128), taille: 10, joueurs: "requis" };
  m = await jouer({ ...fabric, modpack, mods: [mod("waystones"), mod("cobblemon", { duPack: true }), mod("menu", { duPack: true, joueurs: "envie" })] });
  r = (await appel("/public/pack?id=modde")).j;
  verifie("modpack : ses mods viennent du .mrpack, les autres du pack", m.requis === 3 && m.modpack.titre === "Cobblemon" && r.modpack.url === modpack.url && r.pack.map((x) => x.chemin).join() === "mods/waystones.jar", [m, r]);
  verifie("modpack : une appli qui ne les connaît pas ne peut pas héberger", (await vieille(["logiciel"])).statut === 409 && !!(await vieille(["logiciel", "modpack"])).j.jeton);
  await jouer(fabric);
  m = await jouer({ ...fabric, mods: [] }, "enligne");
  verifie("mods : liste changée en pleine partie, le pack reste celui des mods qui tournent", m.pack === 2, m);
  verifie("mods : la partie finie, le pack suit la nouvelle liste", (await appel("/etat", { entetes: adm })).j.mods.pack === 0);
  verifie("mods : liste illisible, appli d'avant refusée", (await jouer("{")).logiciel === "inconnu" && (await vieille()).statut === 409);
  verifie("mods : retour à une sauvegarde de Paper, tout le monde peut héberger", (await jouer(null)) === null && !!(await vieille()).j.jeton && (await appel("/public/pack?id=modde")).statut === 404);
}
// Une génération neuve où un seul joueur sur trente a bougé : la page ne relit que ses fichiers à lui, plusieurs à la fois et six au plus (ce
// que Cloudflare ouvre par requête). Les morts d'une partie que personne n'a regardée se lisent de même.
{
  const adm = { "x-admin": "admin-test", "x-salon": "foule" }, poster = (c, corps) => appel(c, { methode: "POST", entetes: adm, corps }), fichiers = {}, aQui = new Map(), vraiGet = SEAU.get, lent = [], large = [];
  await poster("/admin/serveur", { id: "foule", nom: "Foule", nouveau: true });
  const uuid = (i) => "10000000-0000-4000-8000-0000000000" + (10 + i);
  const poser = (chemin, o, i) => { const e = createHash("sha256").update(o).digest("hex"); objets.set("foule/objets/" + e, new Uint8Array(gzipSync(o))); fichiers[chemin] = { h: e, t: o.length }; aQui.set("foule/objets/" + e, i); };
  const position = (i, g) => { const n = Buffer.alloc(39); n.set([10, 0, 0, 9, 0, 3, 80, 111, 115, 6, 0, 0, 0, 3]); n.writeDoubleBE(i, 14); n.writeDoubleBE(g, 22); return gzipSync(n); };
  const joueur = (i, g) => {
    poser("world/stats/" + uuid(i) + ".json", JSON.stringify({ stats: { "minecraft:custom": { "minecraft:deaths": g, "minecraft:play_time": i } } }), i);
    poser("world/advancements/" + uuid(i) + ".json", JSON.stringify({ "minecraft:story/root": { done: true, criteria: { i, g } } }), i);
    poser("world/playerdata/" + uuid(i) + ".dat", position(i, g), i);
  };
  for (let i = 0; i < 30; i++) joueur(i, 1);
  poser("world/level.dat", gzipSync(Buffer.from([10, 0, 0, 0])));
  poser("usercache.json", JSON.stringify(Array.from({ length: 30 }, (_, i) => ({ uuid: uuid(i), name: "J" + i, expiresOn: "2026-12-25 21:15:00 +0100" }))));
  const jeton = (await poster("/prendre", { machine: "pc-a", pseudo: "A" })).j.jeton;
  let g = 0, lus = [], enVol = 0, pic = 0;
  const publier = async () => { r = await poster("/monde", { jeton, base: g, fichiers }); g = r.j.generation; };
  SEAU.get = async (k) => { lus.push(k); pic = Math.max(pic, ++enVol); await new Promise(setImmediate); enVol--; return vraiGet(k); };
  const lire = async (route, enNombre) => {
    pic = 0;
    const j = (await appel("/public/" + route + "?id=foule")).j;
    if (enNombre && pic < 2) lent.push(route);
    if (pic > 6) large.push(route + " : " + pic);
    return j;
  };
  try {
    await publier();
    for (const route of ["joueurs", "carte", "progres", "morts", "semaine"]) await lire(route, true);
    joueur(7, 2); await publier(); lus = [];
    const [j, c, p, sem] = [await lire("joueurs"), await lire("carte"), await lire("progres"), await lire("semaine")], relus = [...new Set(lus.filter((k) => aQui.get(k) !== undefined && aQui.get(k) !== 7))];
    verifie("page d'un serveur, trente joueurs : tous lus, celui qui a bougé à jour", [j, c, p].every((x) => x.joueurs.length === 30) && j.joueurs.find((x) => x.uuid === uuid(7)).morts === 2, [j, c, p].map((x) => x.joueurs.length));
    verifie("page d'un serveur créé aujourd'hui : ses premières parties sont dans la semaine et le mois", sem.semaine[uuid(7)].morts === 2 && sem.mois[uuid(8)].morts === 1 && sem.jours.length === 7, sem);
    verifie("page d'un serveur, génération neuve : les fichiers qui n'ont pas changé ne sont pas relus (passe par tirerDesFichiers)", !relus.length, relus.length + " relus");
    verifie("page d'un serveur, génération neuve : son manifeste n'est lu qu'une fois (passe par manifestePublic)", lus.filter((k) => k === "foule/mondes/" + g + ".json").length === 1, lus.filter((k) => k.includes("/mondes/")));
    // Un ménage en cours de partie lit aussi les morts : fini, et ce qu'il a lu défait.
    const mortsAvant = objets.get("foule/morts.json");
    for (let k = 0; k < 14; k++) { joueur(7, g + 1); await publier(); }
    await Promise.all(menages); objets.set("foule/morts.json", mortsAvant);
    lus = [];
    const m = await lire("morts", true), deux = lus.filter((k, i) => lus.indexOf(k) !== i && aQui.has(k));
    verifie("morts de quatorze générations d'un coup : toutes comptées, rien lu deux fois", m.generation === g && m.morts.filter((x) => x.uuid === uuid(7)).reduce((n, x) => n + x.n, 0) === g && !deux.length, [m.generation, g, deux]);
    verifie("lectures de R2 : jamais une par une quand il y en a beaucoup (passe par aLaFois)", !lent.length, lent);
    verifie("lectures de R2 : six à la fois au plus par requête (passe par aLaFois)", !large.length, large);
  } finally { SEAU.get = vraiGet; }
}
verifie("tronçons : calculés à part sur toutes les offres (2 s au pire, un Worker gratuit n'a que 10 ms)", instances.has("calcul:envoi:banc") && instances.has("calcul:reception:banc"), [...instances.keys()]);
if (env.CALCUL_A_PART) verifie("installation guidée : envois et page calculés à part", instances.has("calcul:envoi:banc") && instances.has("calcul:page:banc"), [...instances.keys()]);
console.log(`\n${ok} réussis, ${ko} en échec`);
process.exit(ko ? 1 : 0);
