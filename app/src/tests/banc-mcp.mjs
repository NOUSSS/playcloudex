// Banc du Worker cloudex-mcp (worker/mcp.js) : compte à phrase, OAuth, protocole MCP et outils sur un petit
// monde fabriqué ici. Tout en mémoire ; le temps avance par Date.now. Usage : node banc-mcp.mjs <dépôt>
import { gzipSync, deflateSync } from "node:zlib";
import { createHash } from "node:crypto";
const [, , depot] = process.argv;
const vraiMaintenant = Date.now;
let decalage = 0;
Date.now = () => vraiMaintenant() + decalage;
const mod = await import(depot + "/app/src/worker/mcp.js");
const W = mod.default, Gardien = mod.Gardien;
const { MOTS } = await import(depot + "/app/src/worker/mcp-mots.js");

let ok = 0, ko = 0;
const verifie = (n, c, d) => { if (c) { ok++; console.log("OK   ", n); } else { ko++; console.log("ECHEC", n, String(typeof d === "string" ? d : JSON.stringify(d)).slice(0, 600)); } };
const sha = (o) => createHash("sha256").update(o).digest("hex");
const b64url = (o) => Buffer.from(o).toString("base64url");

// ------------------------------------------------------------------ NBT et régions fabriqués

const B = (v) => ({ t: 1, v }), L = (v) => ({ t: 4, v }), F = (v) => ({ t: 5, v }), LA = (v) => ({ t: 12, v });
function typeDe(v) {
  if (v && v.t) return v.t;
  if (typeof v === "string") return 8;
  if (typeof v === "number") return Number.isInteger(v) ? 3 : 6;
  if (Array.isArray(v)) return 9;
  return 10;
}
function nbt(racine) {
  const morceaux = [];
  const u8 = (n) => morceaux.push(Buffer.from([n & 255]));
  const chaine = (s) => { const b = Buffer.from(s, "utf8"); const l = Buffer.alloc(2); l.writeUInt16BE(b.length); morceaux.push(l, b); };
  const valeur = (t, v) => {
    const x = v && v.t ? v.v : v;
    const b = Buffer.alloc(8);
    switch (t) {
      case 1: b.writeInt8(x); morceaux.push(b.subarray(0, 1)); break;
      case 3: b.writeInt32BE(x); morceaux.push(b.subarray(0, 4)); break;
      case 4: b.writeBigInt64BE(BigInt(x)); morceaux.push(b); break;
      case 5: b.writeFloatBE(x); morceaux.push(b.subarray(0, 4)); break;
      case 6: b.writeDoubleBE(x); morceaux.push(b); break;
      case 8: chaine(x); break;
      case 9: { const tt = x.length ? typeDe(x[0]) : 0; u8(tt); const l = Buffer.alloc(4); l.writeInt32BE(x.length); morceaux.push(l); for (const e of x) valeur(tt, e); break; }
      case 10: for (const [k, e] of Object.entries(x)) { const tt = typeDe(e); u8(tt); chaine(k); valeur(tt, e); } u8(0); break;
      case 12: { const l = Buffer.alloc(4); l.writeInt32BE(x.length); morceaux.push(l); for (const e of x) { const q = Buffer.alloc(8); q.writeBigInt64BE(BigInt.asIntN(64, e)); morceaux.push(q); } break; }
    }
  };
  u8(10); chaine(""); valeur(10, racine);
  return Buffer.concat(morceaux);
}
// États de blocs tassés (4 bits au moins, sans chevauchement) : f(x, y, z) → indice de palette.
function tasser(taillePalette, f) {
  const bits = Math.max(4, Math.ceil(Math.log2(taillePalette))), parLong = Math.floor(64 / bits);
  const longs = new Array(Math.ceil(4096 / parLong)).fill(0n);
  for (let y = 0; y < 16; y++) for (let z = 0; z < 16; z++) for (let x = 0; x < 16; x++) {
    const i = (y << 8) | (z << 4) | x;
    longs[Math.floor(i / parLong)] |= BigInt(f(x, y, z)) << BigInt((i % parLong) * bits);
  }
  return longs;
}
// Région .mca : { "cx,cz": nbt } ; dates en secondes.
function region(chunks, date) {
  const corps = [];
  const tete = Buffer.alloc(8192);
  let secteur = 2;
  for (const [cle, n] of Object.entries(chunks)) {
    const [cx, cz] = cle.split(",").map(Number);
    const z = deflateSync(nbt(n));
    const bloc = Buffer.alloc(Math.ceil((z.length + 5) / 4096) * 4096);
    bloc.writeUInt32BE(z.length + 1, 0); bloc[4] = 2; z.copy(bloc, 5);
    const k = (cz & 31) * 32 + (cx & 31);
    tete.writeUInt32BE((secteur << 8) | (bloc.length / 4096), 4 * k);
    tete.writeUInt32BE(date, 4096 + 4 * k);
    secteur += bloc.length / 4096;
    corps.push(bloc);
  }
  return Buffer.concat([tete, ...corps]);
}

// ------------------------------------------------------------------ faux Cloudflare

const objets = new Map();   // clé → { octets, uploaded, customMetadata }
const mettre = (k, v, meta, quand) => objets.set(k, { octets: Buffer.isBuffer(v) ? v : Buffer.from(typeof v === "string" ? v : JSON.stringify(v)), uploaded: new Date(quand || Date.now()), customMetadata: meta || {} });
const SEAU = {
  async get(k) {
    const o = objets.get(k);
    if (!o) return null;
    return { body: new Response(o.octets).body, uploaded: o.uploaded, customMetadata: o.customMetadata, size: o.octets.length,
      text: async () => o.octets.toString("utf8"), json: async () => JSON.parse(o.octets.toString("utf8")), arrayBuffer: async () => o.octets };
  },
  async list({ prefix = "" } = {}) {
    return { objects: [...objets.keys()].filter((k) => k.startsWith(prefix)).sort().map((key) => ({ key, size: objets.get(key).octets.length, uploaded: objets.get(key).uploaded, customMetadata: objets.get(key).customMetadata })), truncated: false };
  },
};
// Un fichier du monde : gzippé sous son sha256, comme l'appli l'envoie.
const fichier = (id, contenu) => { const b = Buffer.isBuffer(contenu) ? contenu : Buffer.from(typeof contenu === "string" ? contenu : JSON.stringify(contenu)); const h = sha(b); mettre(id + "/objets/" + h, gzipSync(b)); return { h, t: b.length }; };

const NOUSS = "0a0b0c0d-1111-3222-8333-444455556666", MASQUE = "0badc0de-1111-3222-8333-444455556666";
const CODES = { principal: "ABCD-EFGH-JKLM", pal: "PALW-0000-1111", autre: "AUTR-2222-3333" };
mettre("registre/serveurs.json", { serveurs: {
  principal: { nom: "Survie Lagon", jeu: "minecraft", code: CODES.principal, joueursMasques: [MASQUE], adresses: { java: "survie.exemple.fr" } },
  pal: { nom: "Lagon Palworld", jeu: "palworld", code: CODES.pal },
  autre: { nom: "Autre", jeu: "minecraft", code: CODES.autre },
} });

const maintenant = Date.now();
const date1 = maintenant - 3 * 3600000, date2 = maintenant - 600000;
// Section y 64..79 : sol de pierre à y 64, entonnoir (vers le bas) en 2 64 2, coffre en 1 65 1.
const palette = [{ Name: "minecraft:air" }, { Name: "minecraft:stone" }, { Name: "minecraft:hopper", Properties: { facing: "down", enabled: "true" } }, { Name: "minecraft:chest", Properties: { facing: "north", type: "single" } }];
const indice = (x, y, z) => (y === 0 ? (x === 2 && z === 2 ? 2 : 1) : y === 1 && x === 1 && z === 1 ? 3 : 0);
const chunk = (avecCoffre) => ({
  DataVersion: 4440, xPos: 0, zPos: 0, yPos: -4, Status: "minecraft:full", InhabitedTime: L(72000 * 5), LastUpdate: L(123),
  sections: [{ Y: B(4), block_states: { palette, data: LA(tasser(palette.length, indice)) }, biomes: { palette: ["minecraft:plains"] } }],
  block_entities: avecCoffre ? [
    { id: "minecraft:chest", x: 1, y: 65, z: 1, Items: [{ Slot: B(0), id: "minecraft:string", count: 12 }, { Slot: B(1), id: "minecraft:diamond_pickaxe", count: 1, components: { "minecraft:enchantments": { "minecraft:efficiency": 5 } } }] },
    { id: "minecraft:hopper", x: 2, y: 64, z: 2, Items: [], TransferCooldown: 0 },
    { id: "minecraft:mob_spawner", x: 6, y: 20, z: 6, SpawnData: { entity: { id: "minecraft:spider" } }, Delay: 20 },
  ] : [],
});
const entites = { DataVersion: 4440, Position: [0, 0], Entities: [
  { id: "minecraft:villager", Pos: [1.5, 65.0, 3.5], Health: F(20), VillagerData: { profession: "minecraft:farmer", level: 2, type: "minecraft:plains" },
    Brain: { memories: { "minecraft:home": { value: { pos: [1, 65, 4], dimension: "minecraft:overworld" } }, "minecraft:job_site": { value: { pos: [3, 65, 3], dimension: "minecraft:overworld" } } } } },
  { id: "minecraft:spider", Pos: [5.5, 65.0, 5.5], Health: F(16), "Paper.SpawnReason": "SPAWNER" },
] };
const poi = { DataVersion: 4440, Sections: { "4": { Valid: B(1), Records: [{ type: "minecraft:home", pos: [1, 65, 4], free_tickets: 0 }, { type: "minecraft:farmer", pos: [3, 65, 3], free_tickets: 0 }] } } };
const joueurNbt = (x) => ({
  DataVersion: 4440, Pos: [x, 65.0, 2.5], Rotation: [F(90), F(0)], Dimension: "minecraft:overworld", Health: F(18.5), foodLevel: 17, XpLevel: 31, playerGameType: 0,
  Inventory: [{ Slot: B(0), id: "minecraft:netherite_sword", count: 1 }, { Slot: B(9), id: "minecraft:string", count: 5 }],
  EnderItems: [{ Slot: B(0), id: "minecraft:dragon_egg", count: 1 }],
  bukkit: { lastKnownName: "Kenzo92", firstPlayed: L(date1 - 86400000), lastPlayed: L(date2) },
});
const stats = (n) => ({ stats: { "minecraft:custom": { "minecraft:play_time": 72000 * n, "minecraft:deaths": 2 }, "minecraft:mined": { "minecraft:stone": 100 * n } }, DataVersion: 4440 });
const avecRegions = (gen) => ({
  "server.properties": fichier("principal", "motd=Survie\nrcon.password=hunter2-tres-secret\nserver-ip=82.66.1.23\nmanagement-server-secret=\nmax-players=10\n"),
  "usercache.json": fichier("principal", [{ uuid: NOUSS, name: "Kenzo92" }, { uuid: MASQUE, name: "DoubleCache" }]),
  "banned-players.json": fichier("principal", []),
  "world/level.dat": fichier("principal", gzipSync(nbt({ Data: { LevelName: "world", DataVersion: 4440, Version: { Name: "26.1", Id: 4440 }, DayTime: L(30000 + gen), Time: L(123456) } }))),
  // Rangement 26.3 : règles de jeu par dimension, cartes à part.
  "world/dimensions/minecraft/overworld/data/minecraft/game_rules.dat": fichier("principal", gzipSync(nbt({ DataVersion: 4440, data: { "minecraft:spawn_mobs": B(0), "minecraft:advance_time": B(1) } }))),
  "world/dimensions/minecraft/the_nether/data/minecraft/game_rules.dat": fichier("principal", gzipSync(nbt({ DataVersion: 4440, data: { "minecraft:nether_seule": B(1) } }))),
  "world/data/minecraft/maps/0.dat": fichier("principal", gzipSync(nbt({ DataVersion: 4440, data: { xCenter: 0, zCenter: 0 } }))),
  "world/dimensions/minecraft/overworld/region/r.0.0.mca": fichier("principal", region({ "0,0": chunk(gen === 2) }, Math.floor((gen === 2 ? date2 : date1) / 1000))),
  "world/dimensions/minecraft/overworld/entities/r.0.0.mca": fichier("principal", region({ "0,0": entites }, Math.floor(date1 / 1000))),
  "world/dimensions/minecraft/overworld/poi/r.0.0.mca": fichier("principal", region({ "0,0": poi }, Math.floor(date1 / 1000))),
  ["world/players/data/" + NOUSS + ".dat"]: fichier("principal", gzipSync(nbt(joueurNbt(gen === 2 ? 4.5 : 3.5)))),
  ["world/players/data/" + MASQUE + ".dat"]: fichier("principal", gzipSync(nbt(joueurNbt(9.5)))),
  ["world/players/stats/" + NOUSS + ".json"]: fichier("principal", stats(gen)),
  "plugins/Geyser-Spigot/key.pem": fichier("principal", "-----BEGIN PRIVATE KEY-----\nABC\n-----END PRIVATE KEY-----\n"),
  "plugins/Geyser-Spigot/config.yml": fichier("principal", "bedrock:\n  port: 19132\nfloodgate-key-file: key.pem\nremote:\n  auth-type: floodgate\n"),
  "plugins/Essai/config.yml": fichier("principal", "a:\r\n  password: secret-un\r\nb:\r\n  token: |\r\n    secret-deux\r\n    secret-trois\r\n  api-keys:\r\n  - secret-quatre\r\n  port: 25565\r\nurl: mysql://moi:secret-cinq@base:3306/x\r\njdbc-url=jdbc:mysql://base/x?user=moi&password=secret-sept\r\nOptionSettings=(AdminPassword=\"secret-huit\",Nom=\"ok\")\r\n"),
  "plugins/Essai/bloc-notes.yml": fichier("principal", Buffer.from("\ufeffpassword: secret-six\r\nport: 7\r\n", "utf16le")),
  "logs/latest.log": fichier("principal", "[12:00:00] Kenzo92[/82.66.1.23:51234] logged in\n[12:00:01] ip 2a01:e0a:1f2:3450::1 vue\n"),
  "world/icon.png": fichier("principal", Buffer.from("89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000d4944415478da63f8ffff3f0005fe02fea7d6a4a00000000049454e44ae426082", "hex")),
});
mettre("principal/mondes/1.json", { generation: 1, date: date1, par: "Kenzo92", fichiers: avecRegions(1) }, { par: "Kenzo92" }, date1);
mettre("principal/mondes/2.json", { generation: 2, date: date2, par: "Kenzo92", base: 1, fichiers: avecRegions(2) }, { par: "Kenzo92" }, date2);
mettre("principal/reperes.json", { reperes: [{ nom: "Base", type: "maison", dim: "overworld", x: 10, y: 64, z: -20, note: "la vraie" }] });

const etats = { principal: { generation: 2, majMonde: date2, parQui: "Kenzo92", hebergeur: { pseudo: "Kenzo92", depuis: date1, signal: Date.now(), etat: "enligne", joueurs: ["Kenzo92"] },
  reserve: { machine: "machine-secrete-41", pseudo: "Malo481", jusqua: Date.now() + 600000 }, coupure: { machine: "machine-secrete-42", pseudo: "Malo481", quand: date1, envoi: date1 } } };
let rattrapage = null;   // { appels, fini } : cloudex-serveurs relit des heures de morts avant de répondre
let iaAutorisee = true;
const env = {
  SEAU, POIVRE: "poivre-du-banc",
  COORD: { idFromName: (n) => n, get: (id) => ({ fetch: async (r) => (new URL(r.url).pathname === "/ia" ? Response.json((await r.json()).quoi === "etat" ? { ok: true, ia: iaAutorisee, direct: false, heberge: true } : { ok: false, erreur: iaAutorisee === "lire" ? "ia" : "direct", heberge: true }) : etats[id] ? Response.json({ ...etats[id], maintenant: Date.now() }) : new Response("{}", { status: 404 })) }) },
  JEU: { fetch: async (r) => {
    const u = new URL(r.url);
    if (u.pathname === "/admin/serveurs") return new Response("{}", { status: r.headers.get("x-admin") === "cle-admin" ? 200 : 403 });
    if (u.pathname === "/public/morts" && rattrapage) { rattrapage.appels++; await rattrapage.fini; mettre("principal/morts.json", { v: 1, derniere: 2, morts: [{ uuid: NOUSS, quand: date2, par: { "minecraft:zombie": 1 } }] }); }
    if (u.pathname === "/public/morts") return Response.json({ generation: 2, morts: [{ uuid: NOUSS, quand: date1, par: { "minecraft:zombie": 1 }, pos: [1, 64, 1], dim: "overworld" }] });
    return new Response("{}", { status: 404 });
  } },
};
// Gardien en mémoire (API de stockage des Durable Objects).
const stock = new Map();
let alarme = null;
const storage = {
  async get(k) { if (Array.isArray(k)) return new Map(k.filter((x) => stock.has(x)).map((x) => [x, structuredClone(stock.get(x))])); return stock.has(k) ? structuredClone(stock.get(k)) : undefined; },
  async put(k, v) { if (typeof k === "object") { for (const [a, b] of Object.entries(k)) stock.set(a, structuredClone(b)); } else stock.set(k, structuredClone(v)); },
  async delete(k) { if (Array.isArray(k)) { let n = 0; for (const x of k) n += stock.delete(x) ? 1 : 0; return n; } return stock.delete(k); },
  async list({ prefix = "" } = {}) { return new Map([...stock.keys()].filter((k) => k.startsWith(prefix)).sort().map((k) => [k, structuredClone(stock.get(k))])); },
  async getAlarm() { return alarme; }, async setAlarm(t) { alarme = t; },
};
const gardien = new Gardien({ storage }, env);
env.GARDIEN = { idFromName: (n) => n, get: () => ({ fetch: (u, init) => gardien.fetch(new Request(u, init)) }) };

// fetch du Worker : seulement les documents clients (CIMD) de ce banc.
const DOC_AGENT = "https://agent.exemple.net/client.json";
globalThis.fetch = async (u) => {
  const url = String(u && u.url ? u.url : u);
  if (url === DOC_AGENT) return Response.json({ client_id: DOC_AGENT, client_name: "Claude", redirect_uris: ["https://agent.exemple.net/retour"] });
  if (url === "https://faux.exemple.net/c.json") return Response.json({ client_id: "https://autre.exemple.net/c.json", redirect_uris: ["https://faux.exemple.net/r"] });
  throw new Error("réseau coupé dans le banc : " + url);
};

const O = "https://cloudex-mcp.banc", apresReponse = [];   // ce que le Worker finit une fois sa réponse partie
async function appel(chemin, { methode = "GET", entetes = {}, corps, formulaire } = {}) {
  const init = { method: methode, headers: { "CF-Connecting-IP": "203.0.113.9", ...entetes } };
  if (formulaire) { init.body = new URLSearchParams(formulaire).toString(); init.headers["Content-Type"] = "application/x-www-form-urlencoded"; }
  else if (corps !== undefined) { init.body = typeof corps === "string" ? corps : JSON.stringify(corps); init.headers["Content-Type"] = init.headers["Content-Type"] || "application/json"; }
  const r = await W.fetch(new Request(O + chemin, init), env, { waitUntil: (p) => apresReponse.push(p) });
  const texte = await r.text();
  let j = null;
  try { j = JSON.parse(texte); } catch (e) {}
  return { statut: r.status, j, texte, entetes: r.headers };
}

// ------------------------------------------------------------------ compte de l'appli

let r = await appel("/compte/creer", { methode: "POST", corps: { appli: "appli-essai-0001", pseudo: "Kenzo92", codes: ["MAUVAIS-CODE"] } });
verifie("compte : refusé sans code valable", r.statut === 403, r.j);
r = await appel("/compte/creer", { methode: "POST", corps: { appli: "appli-essai-0001", pseudo: "Kenzo92", codes: ["abcd efgh jklm", "MAUVAIS"] } });
const phrase = r.j && r.j.phrase;
verifie("compte créé : 4 mots de la liste, serveur du code", r.statut === 200 && phrase.split(" ").length === 4 && phrase.split(" ").every((m) => MOTS.includes(m)) && r.j.serveurs.length === 1 && r.j.serveurs[0].id === "principal" && r.j.mcp === O + "/mcp", r.j);
const sansAccent = (t) => t.normalize("NFD").replace(/[\u0300-\u036f]/g, "");
const tapee = sansAccent(phrase).toUpperCase().split(" ").join(" - ");
r = await appel("/compte/synchro", { methode: "POST", corps: { phrase: tapee, appli: "appli-essai-0002", pseudo: "Malo", codes: [CODES.pal] } });
verifie("synchro d'une 2e appli (phrase en majuscules sans accents) : 2 serveurs", r.statut === 200 && r.j.phrase === phrase && r.j.serveurs.map((s) => s.id).join() === "principal,pal", r.j);
verifie("synchro : aucun code dans la réponse", !JSON.stringify(r.j).includes(CODES.pal) && r.j.codes === undefined, r.j);
// PC réinstallé : la phrase rend les codes ; une appli déjà connue, sans plus aucun code, garde ce qu'elle avait rangé.
r = await appel("/compte/retrouver", { methode: "POST", corps: { phrase, appli: "appli-essai-0002", codes: [] } });
verifie("retrouver : les codes des 2 serveurs reviennent", r.statut === 200 && r.j.codes.length === 2 && r.j.codes.includes(CODES.pal) && r.j.serveurs.map((s) => s.id).join() === "principal,pal", r.j);
r = await appel("/compte/retrouver", { methode: "POST", corps: { phrase: MOTS.slice(8, 12).join(" "), appli: "appli-essai-0002", codes: [] } });
verifie("retrouver avec une phrase d'aucun compte : 404, aucun code", r.statut === 404 && !r.j.codes, r.j);
r = await appel("/compte/synchro", { methode: "POST", corps: { phrase: "lampe tigre oceann biscuit", appli: "appli-essai-0002", codes: [] } });
verifie("faute de frappe : le mot est nommé", r.statut === 400 && /oceann/.test(r.j.erreur), r.j);
const autre = MOTS.slice(0, 4).join(" ") === phrase ? MOTS.slice(4, 8).join(" ") : MOTS.slice(0, 4).join(" ");
r = await appel("/compte/synchro", { methode: "POST", corps: { phrase: autre, appli: "appli-essai-0002", codes: [] } });
verifie("phrase d'aucun compte : 404", r.statut === 404, r.j);
r = await appel("/compte/synchro", { methode: "POST", corps: { phrase, appli: "x", codes: [] } });
verifie("identifiant d'appli trop court : 400", r.statut === 400, r.j);

// ------------------------------------------------------------------ métadonnées OAuth

r = await appel("/.well-known/oauth-protected-resource/mcp");
verifie("PRM : ressource = /mcp, serveur d'autorisation = l'origine", r.statut === 200 && r.j.resource === O + "/mcp" && r.j.authorization_servers[0] === O, r.j);
r = await appel("/.well-known/oauth-authorization-server");
verifie("AS : PKCE S256, CIMD, inscription, iss", r.statut === 200 && r.j.issuer === O && r.j.code_challenge_methods_supported.includes("S256") && r.j.client_id_metadata_document_supported === true && r.j.registration_endpoint === O + "/oauth/inscription" && r.j.authorization_response_iss_parameter_supported, r.j);
r = await appel("/mcp", { methode: "POST", corps: { jsonrpc: "2.0", id: 1, method: "initialize", params: {} } });
verifie("/mcp sans jeton : 401 avec resource_metadata", r.statut === 401 && /resource_metadata="https:\/\/cloudex-mcp\.banc\/\.well-known\/oauth-protected-resource\/mcp"/.test(r.entetes.get("WWW-Authenticate") || ""), r.entetes.get("WWW-Authenticate"));
r = await appel("/mcp", { methode: "OPTIONS" });
verifie("CORS : préflight", r.statut === 204 && r.entetes.get("Access-Control-Allow-Origin") === "*" && /Mcp-Method/.test(r.entetes.get("Access-Control-Allow-Headers")), r.statut);

// ------------------------------------------------------------------ inscription et autorisation

r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "Evil", redirect_uris: ["javascript:alert(1)"] } });
verifie("inscription : retour javascript: refusé", r.statut === 400, r.j);
for (const u of ["ms-settings:/x", "microsoft-edge:/x", "search-ms:/x", "appli:/x?vers=https://exemple.net", "appli:/x?vers=https%253A%252F%252Fexemple.net"]) {
  r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "Evil", redirect_uris: [u] } });
  verifie("inscription : retour qui ouvre autre chose qu'une appli refusé (" + u + ")", r.statut === 400, r.j);
}
r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "Evil", redirect_uris: ["http://exemple.net/cb"] } });
verifie("inscription : http hors de ce PC refusé", r.statut === 400, r.j);
r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "Claude", redirect_uris: ["https://claude.ai/api/mcp/auth_callback"], token_endpoint_auth_method: "none" } });
const claude = r.j && r.j.client_id;
verifie("inscription de Claude (sans état)", r.statut === 201 && /^cx_/.test(claude) && r.j.token_endpoint_auth_method === "none", r.j);

const verificateur = b64url(Buffer.from("verificateur-du-banc-assez-long-pour-pkce-0123456789"));
const defi = b64url(createHash("sha256").update(verificateur).digest());
const RETOUR = "https://claude.ai/api/mcp/auth_callback";
const demande = (extra = {}) => ({ response_type: "code", client_id: claude, redirect_uri: RETOUR, state: "etat-123", code_challenge: defi, code_challenge_method: "S256", resource: O + "/mcp", ...extra });
const qs = (o) => "?" + new URLSearchParams(o).toString();

r = await appel("/autoriser" + qs(demande()));
verifie("page : Claude reconnu (nom, logo, domaine)", r.statut === 200 && /Relier Claude à Cloudex/.test(r.texte) && /#D97757/.test(r.texte) && /claude\.ai/.test(r.texte) && /name="phrase"/.test(r.texte), r.texte.slice(0, 300));
verifie("page : CSP, pas de cadre, pas de cache", /frame-ancestors 'none'/.test(r.entetes.get("Content-Security-Policy")) && r.entetes.get("X-Frame-Options") === "DENY" && /no-store/.test(r.entetes.get("Cache-Control")), [...r.entetes]);
verifie("page : aucun <script>", !/<script/i.test(r.texte), "");
r = await appel("/autoriser" + qs(demande({ redirect_uri: "https://evil.exemple.net/cb" })));
verifie("retour non déclaré : page d'erreur, pas de redirection", r.statut === 400 && /Adresse de retour refusée/.test(r.texte), r.statut);
r = await appel("/autoriser" + qs(demande({ code_challenge: "", code_challenge_method: "" })));
verifie("sans PKCE : renvoyé à l'agent avec invalid_request et state", r.statut === 302 && /error=invalid_request/.test(r.entetes.get("Location")) && /state=etat-123/.test(r.entetes.get("Location")), r.entetes.get("Location"));
r = await appel("/autoriser" + qs(demande({ resource: "https://autre.exemple.net/mcp" })));
verifie("ressource d'un autre serveur : invalid_target", r.statut === 302 && /error=invalid_target/.test(r.entetes.get("Location")), r.entetes.get("Location"));
r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "Claude", logo_uri: "https://evil.exemple.net/claude.png", redirect_uris: ["https://evil.exemple.net/cb"] } });
const imposteur = r.j && r.j.client_id;
r = await appel("/autoriser" + qs(demande({ client_id: imposteur, redirect_uri: "https://evil.exemple.net/cb" })));
verifie("site inconnu qui se dit Claude : montré par son domaine, sans logo", r.statut === 200 && /Relier evil\.exemple\.net à Cloudex/.test(r.texte) && !/Relier Claude/.test(r.texte) && !/claude\.png/.test(r.texte) && !/#D97757/.test(r.texte), r.texte.slice(0, 400));
r = await appel("/autoriser" + qs(demande({ client_id: imposteur, redirect_uri: "https://evil.exemple.net/cb", response_type: "x" })));
verifie("demande fautive d'un site inconnu : page, pas de redirection", r.statut === 400 && !r.entetes.get("Location") && /Demande refusée/.test(r.texte), r.statut);
r = await appel("/autoriser" + qs({ ...demande(), client_id: "cx_pas-du-json" }));
verifie("client_id illisible : page d'erreur", r.statut === 400 && /Agent inconnu/.test(r.texte), r.statut);

r = await appel("/autoriser", { methode: "POST", formulaire: { ...demande(), etape: "phrase", phrase: autre } });
verifie("mauvaise phrase : redemandée, avec où la trouver", r.statut === 400 && /aucun compte/.test(r.texte) && /Mon compte/.test(r.texte), r.statut);
r = await appel("/autoriser", { methode: "POST", formulaire: { ...demande(), etape: "phrase", phrase: "trois mots seulement" } });
verifie("3 mots : redemandée", r.statut === 400 && /4 mots/.test(r.texte), r.statut);

async function autoriserJusquauCode(phraseTapee, coches, d = demande()) {
  let p = await appel("/autoriser", { methode: "POST", formulaire: { ...d, etape: "phrase", phrase: phraseTapee } });
  const ticket = (/name="ticket" value="([^"]+)"/.exec(p.texte) || [])[1];
  const proposes = [...p.texte.matchAll(/name="propose" value="([^"]+)"/g)].map((m) => m[1]);
  const f = new URLSearchParams({ ...d, etape: "serveurs", ticket: ticket || "" });
  for (const id of proposes) f.append("propose", id);
  for (const id of coches) f.append("serveur", id);
  const fin = await W.fetch(new Request(O + "/autoriser", { method: "POST", headers: { "Content-Type": "application/x-www-form-urlencoded", "CF-Connecting-IP": "203.0.113.9" }, body: f.toString() }), env, {});
  const texte = await fin.text();
  const lien = (/http-equiv="refresh" content="1;url=([^"]+)"/.exec(texte) || [])[1];
  return { liste: p, ticket, proposes, fin: { statut: fin.status, texte }, lien: lien ? new URL(lien.replace(/&amp;/g, "&")) : null, f };
}
let a = await autoriserJusquauCode(phrase, ["principal"]);
verifie("liste des serveurs du compte, cochés", a.liste.statut === 200 && a.proposes.join() === "principal,pal" && (a.liste.texte.match(/ checked>/g) || []).length === 2 && /\/jeux\/palworld\.png/.test(a.liste.texte), a.liste.texte.slice(0, 200));
verifie("la phrase n'est pas renvoyée dans un champ du formulaire", !/name="phrase"/.test(a.liste.texte), "");
verifie("C'est relié : retour vers l'agent avec code, state et iss", a.fin.statut === 200 && /C'est relié/.test(a.fin.texte) && a.lien && a.lien.origin + a.lien.pathname === RETOUR && a.lien.searchParams.get("state") === "etat-123" && a.lien.searchParams.get("iss") === O && !!a.lien.searchParams.get("code"), a.fin.texte.slice(0, 400));
r = await W.fetch(new Request(O + "/autoriser", { method: "POST", headers: { "Content-Type": "application/x-www-form-urlencoded" }, body: a.f.toString() }), env, {});
verifie("ticket déjà servi : page expirée", r.status === 400 && /expiré/.test(await r.text()), r.status);
const code = a.lien.searchParams.get("code");

// ------------------------------------------------------------------ jetons

r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "authorization_code", code, redirect_uri: RETOUR, client_id: claude, code_verifier: verificateur } });
const jetons = r.j || {};
verifie("échange du code (PKCE bon)", r.statut === 200 && /^cxa_/.test(jetons.access_token) && /^cxr_/.test(jetons.refresh_token) && jetons.token_type === "Bearer" && /no-store/.test(r.entetes.get("Cache-Control")), r.j);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "authorization_code", code, redirect_uri: RETOUR, client_id: claude, code_verifier: verificateur } });
verifie("code servi deux fois : invalid_grant", r.statut === 400 && r.j.error === "invalid_grant", r.j);
let b = await autoriserJusquauCode(phrase, ["principal", "pal"]);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "authorization_code", code: b.lien.searchParams.get("code"), redirect_uri: RETOUR, client_id: claude, code_verifier: b64url(Buffer.from("x".repeat(50))) } });
verifie("mauvais code_verifier : invalid_grant", r.statut === 400 && r.j.error === "invalid_grant", r.j);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "authorization_code", code: b.lien.searchParams.get("code"), redirect_uri: RETOUR, client_id: claude, code_verifier: verificateur } });
verifie("le code est brûlé après un essai raté", r.statut === 400 && r.j.error === "invalid_grant", r.j);
b = await autoriserJusquauCode(phrase, ["principal"]);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "authorization_code", code: b.lien.searchParams.get("code"), redirect_uri: "https://claude.ai/autre", client_id: claude, code_verifier: verificateur } });
verifie("redirect_uri différent : invalid_grant", r.statut === 400 && r.j.error === "invalid_grant", r.j);

// ------------------------------------------------------------------ MCP

const ACCES = jetons.access_token;
let id = 1;
async function rpc(methode, params, { entetes = {}, jeton = ACCES } = {}) {
  return appel("/mcp", { methode: "POST", entetes: { Authorization: "Bearer " + jeton, Accept: "application/json, text/event-stream", ...entetes }, corps: { jsonrpc: "2.0", id: id++, method: methode, ...(params ? { params } : {}) } });
}
r = await rpc("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "banc", version: "1" } });
verifie("initialize (2025-06-18) : version rendue, outils, instructions", r.statut === 200 && r.j.result.protocolVersion === "2025-06-18" && r.j.result.capabilities.tools && /Cloudex/.test(r.j.result.instructions), r.j);
const iconeAnnoncee = r.j && r.j.result && r.j.result.serverInfo.icons && r.j.result.serverInfo.icons[0];
r = await rpc("initialize", { protocolVersion: "2024-01-01" });
verifie("initialize d'une version inconnue : la plus récente avec initialize", r.j.result.protocolVersion === "2025-11-25", r.j);
r = await appel("/mcp", { methode: "POST", entetes: { Authorization: "Bearer " + ACCES }, corps: { jsonrpc: "2.0", method: "notifications/initialized" } });
verifie("notification : 202 sans corps", r.statut === 202 && r.texte === "", r.statut);
r = await rpc("tools/list");
const outils = r.j && r.j.result && r.j.result.tools;
verifie("tools/list : seuls les outils qui construisent changent le monde", Array.isArray(outils) && outils.length > 0 && outils.every((o) => o.annotations.readOnlyHint !== /^(construire|annuler_construction)$/.test(o.name) && o.inputSchema.type === "object"), outils && outils.map((o) => o.name));
r = await rpc("tools/list", { _meta: { "io.modelcontextprotocol/protocolVersion": "2026-07-28", "io.modelcontextprotocol/clientInfo": { name: "banc", version: "1" } } }, { entetes: { "MCP-Protocol-Version": "2026-07-28", "Mcp-Method": "tools/list" } });
verifie("2026-07-28 : tools/list complet avec ttlMs et serverInfo", r.statut === 200 && r.j.result.resultType === "complete" && r.j.result.tools.length === outils.length && r.j.result.ttlMs > 0 && r.j.result._meta["io.modelcontextprotocol/serverInfo"].name === "cloudex", r.j && r.j.result && Object.keys(r.j.result));
r = await rpc("server/discover", { _meta: { "io.modelcontextprotocol/protocolVersion": "2026-07-28" } });
verifie("2026-07-28 : server/discover", r.statut === 200 && r.j.result.supportedVersions.includes("2026-07-28") && r.j.result.supportedVersions.includes("2025-11-25") && r.j.result.capabilities.tools, r.j);
r = await rpc("tools/list", { _meta: { "io.modelcontextprotocol/protocolVersion": "2099-01-01" } });
verifie("version inconnue : 400 UnsupportedProtocolVersion avec la liste", r.statut === 400 && r.j.error.code === -32022 && r.j.error.data.supported.includes("2026-07-28"), r.j);
r = await rpc("tools/list", { _meta: { "io.modelcontextprotocol/protocolVersion": "2026-07-28" } }, { entetes: { "MCP-Protocol-Version": "2025-11-25" } });
verifie("en-tête différent du corps : 400 HeaderMismatch", r.statut === 400 && r.j.error.code === -32020, r.j);
r = await rpc("tools/call", { name: "serveurs", arguments: {}, _meta: { "io.modelcontextprotocol/protocolVersion": "2026-07-28" } }, { entetes: { "Mcp-Name": "=?base64?" + Buffer.from("serveurs").toString("base64") + "?=" } });
verifie("2026-07-28 : tools/call (Mcp-Name en base64)", r.statut === 200 && r.j.result.resultType === "complete" && /Survie Lagon/.test(r.j.result.content[0].text), r.j);
r = await rpc("truc/inconnu", { _meta: { "io.modelcontextprotocol/protocolVersion": "2026-07-28" } });
verifie("2026-07-28 : méthode inconnue → 404", r.statut === 404 && r.j.error.code === -32601, r.j);
r = await rpc("truc/inconnu");
verifie("2025 : méthode inconnue → -32601", r.statut === 200 && r.j.error.code === -32601, r.j);
r = await rpc("tools/call", { name: "pas_un_outil", arguments: {} });
verifie("outil inconnu : -32602", r.j.error && r.j.error.code === -32602, r.j);
r = await appel("/mcp", { methode: "POST", entetes: { Authorization: "Bearer " + ACCES }, corps: "{pas du json" });
verifie("JSON illisible : -32700", r.statut === 400 && r.j.error.code === -32700, r.j);
r = await appel("/mcp", { methode: "GET", entetes: { Authorization: "Bearer " + ACCES } });
verifie("GET /mcp : 405", r.statut === 405, r.statut);
r = await rpc("tools/list", null, { jeton: "cxa_faux" });
verifie("faux jeton : 401 invalid_token", r.statut === 401 && /invalid_token/.test(r.entetes.get("WWW-Authenticate")), r.entetes.get("WWW-Authenticate"));

const outil = async (nom, args = {}) => { const x = await rpc("tools/call", { name: nom, arguments: args }); const res = x.j && x.j.result; return { erreur: !res || res.isError, texte: res && res.content ? res.content.map((c) => c.text || "").join("\n") : JSON.stringify(x.j), contenu: res && res.content }; };
let t = await outil("serveurs");
verifie("serveurs : seulement ceux cochés (pas Lagon Palworld), état en direct", !t.erreur && /Survie Lagon/.test(t.texte) && !/Palworld/.test(t.texte) && /Hébergé par Kenzo92/.test(t.texte) && /génération 2/.test(t.texte), t.texte);
iaAutorisee = false;
t = [await outil("serveurs"), await outil("zone", { serveur: "principal", x1: 0, z1: 0, x2: 1, z2: 1 }), await outil("fichiers", { serveur: "principal" })];
verifie("IA pas autorisée : rien ne se lit, et l'agent sait quoi dire", t.every((x) => /Autoriser l'IA/.test(x.texte) && !/Kenzo92/.test(x.texte)) && t[1].erreur && t[2].erreur, t);
iaAutorisee = "lire";
t = await outil("construire", { serveur: "principal", nom: "un mur", x: 0, y: 64, z: 0, elements: [{ bloc: "stone", de: [0, 0, 0], a: [1, 1, 0] }] });
verifie("agent de l'admin, IA pas autorisée : il lit, et sait pourquoi il ne construit pas", t.erreur && /Tu peux lire ce serveur, pas y construire/.test(t.texte), t.texte);
iaAutorisee = true;
t = await outil("etat_serveur", { serveur: "pal" });
verifie("serveur décoché à la connexion : refusé", t.erreur && /inconnu de ce compte/.test(t.texte), t.texte);
t = await outil("monde", { serveur: "survie lagon" });
verifie("monde : règles de jeu de l'overworld (rangement 26.3), cartes comptées sans être lues", /game_rules\.dat : [^\n]*spawn_mobs/.test(t.texte) && !/nether_seule/.test(t.texte) && /Cartes \(objets carte\) : 1/.test(t.texte) && !/maps\/0\.dat :/.test(t.texte), t.texte);
verifie("monde : version, jour, server.properties sans secret ni IP (secret vide : ligne suivante gardée)", !t.erreur && /Minecraft 26\.1/.test(t.texte) && /management-server-secret=\nmax-players=10/.test(t.texte) && !/hunter2/.test(t.texte) && !/82\.66\.1\.23/.test(t.texte), t.texte);
t = await outil("joueurs");
verifie("joueurs : Kenzo92 en ligne, compte masqué absent", !t.erreur && /Kenzo92 · EN LIGNE/.test(t.texte) && !/DoubleCache/.test(t.texte) && !t.texte.includes(MASQUE), t.texte);
t = await outil("joueur", { joueur: "kenzo92" });
verifie("joueur : inventaire et stats, sans le coffre de l'Ender", !t.erreur && /netherite_sword/.test(t.texte) && /Temps de jeu/.test(t.texte) && !/dragon_egg/.test(t.texte) && /Morts récentes/.test(t.texte), t.texte);
verifie("joueur : morts à jour, rien n'est dit en retard", !/en retard/.test(t.texte), t.texte);
{
  // Des heures de morts à relire : la fiche part avant, avec les morts déjà rangées, et dit qu'il peut en manquer.
  let finir;
  rattrapage = { appels: 0, fini: new Promise((f) => { finir = f; }) };
  mettre("principal/morts.json", { v: 1, derniere: 1, morts: [{ uuid: NOUSS, quand: date1, par: { "minecraft:spider": 1 } }] });
  const sansAttendre = async () => { const secours = setTimeout(finir, 20000), x = await outil("joueur", { joueur: "kenzo92" }); clearTimeout(secours); return x; };
  apresReponse.length = 0;
  const a = await sansAttendre(), b = await sansAttendre();
  verifie("joueur : n'attend pas un long rattrapage des morts, et le dit", [a, b].every((x) => !x.erreur && /Morts récentes : .*spider/.test(x.texte) && /en retard \(lu jusqu'à la génération 1\)[^\n]*peuvent manquer/.test(x.texte)), a.texte);
  verifie("joueur : le rattrapage finit après la réponse, un seul à la fois", rattrapage.appels === 1 && apresReponse.length === 1, [rattrapage.appels, apresReponse.length]);
  finir(); await Promise.all(apresReponse); rattrapage = null;
  const c = await outil("joueur", { joueur: "kenzo92" });
  verifie("joueur : rattrapage fini, les morts sont à jour", /Morts récentes : .*zombie/.test(c.texte) && !/en retard/.test(c.texte), c.texte);
  // Une version de retard, ce qu'on trouve pendant une partie, et trois fiches demandées ensemble : aucune ne part sans la dernière mort.
  mettre("principal/morts.json", { v: 1, derniere: 1, morts: [] });
  rattrapage = { appels: 0, fini: new Promise((f) => setTimeout(f, 200)) };
  const trois = await Promise.all([1, 2, 3].map(() => outil("joueur", { joueur: "kenzo92" })));
  rattrapage = null;
  verifie("joueur : trois fiches à la fois, un rattrapage court, toutes complètes", trois.every((x) => /Morts récentes : .*zombie/.test(x.texte) && !/en retard/.test(x.texte)), trois.map((x) => x.texte.slice(-300)));
  objets.delete("principal/morts.json");
}
t = await outil("joueur", { joueur: "DoubleCache" });
verifie("joueur masqué : introuvable", t.erreur, t.texte);
t = await outil("etat_serveur", { serveur: "principal" });
verifie("etat_serveur : réservation et coupure sans l'identifiant du PC", !t.erreur && /Réservé pour Malo481/.test(t.texte) && /coupure[^\n]*Malo481/.test(t.texte) && !/machine-secrete/.test(t.texte), t.texte);
t = await outil("fichiers", { dossier: "world/players/" });
verifie("fichiers : pas ceux du compte masqué", !t.erreur && t.texte.includes(NOUSS) && !t.texte.includes(MASQUE), t.texte);
t = await outil("fichier", { chemin: "world/players/data/" + MASQUE + ".dat" });
verifie("fichier du compte masqué : introuvable", t.erreur, t.texte);
t = await outil("fichier", { chemin: "usercache.json" });
verifie("usercache.json sans le compte masqué", !t.erreur && /Kenzo92/.test(t.texte) && !/DoubleCache/.test(t.texte), t.texte);
t = await outil("zone", { x1: 0, z1: 0, x2: 4, z2: 4, y1: 64, y2: 66 });
verifie("zone (resume) : entonnoir, coffre et son contenu, temps habité", !t.erreur && /hopper 1/.test(t.texte) && /chest 1/.test(t.texte) && /string ×12/.test(t.texte) && /efficiency 5/.test(t.texte) && /habité 5 h 00/.test(t.texte) && /plains/.test(t.texte), t.texte);
t = await outil("zone", { x1: 0, z1: 0, x2: 3, z2: 3, y1: 64, y2: 65, format: "couches", proprietes: true });
verifie("zone (couches) : plan avec légende et états", !t.erreur && /y=64\n/.test(t.texte) && /hopper\[facing=down,enabled=true\]/.test(t.texte), t.texte);
t = await outil("zone", { x1: 0, z1: 0, x2: 3, z2: 3, y1: 64, y2: 65, format: "liste", bloc: "hopper" });
verifie("zone (liste, filtre) : l'entonnoir à sa place", !t.erreur && /2 64 2 hopper\[facing=down/.test(t.texte) && !/stone/.test(t.texte.split("(x y z état) :")[1] || ""), t.texte);
t = await outil("zone", { x1: 0, z1: 0, x2: 500, z2: 500 });
verifie("zone trop grande : refusée avec la limite", t.erreur && /trop grande/.test(t.texte), t.texte);
t = await outil("entites", { x: 0, z: 0, rayon: 16 });
verifie("entites : villageois (métier, lit), araignée de générateur", !t.erreur && /farmer niveau 2/.test(t.texte) && /lit 1 65 4/.test(t.texte) && /apparu : spawner/.test(t.texte), t.texte);
t = await outil("chercher", { quoi: "bloc", id: "hopper", x: 0, z: 0, rayon: 32 });
verifie("chercher bloc", !t.erreur && /2 64 2 hopper/.test(t.texte), t.texte);
t = await outil("chercher", { quoi: "entite_bloc", id: "spawner", x: 0, z: 0, rayon: 32 });
verifie("chercher entite_bloc « spawner » : trouve les mob_spawner", !t.erreur && /mob_spawner \(6 20 6\)/.test(t.texte) && /spider/.test(t.texte), t.texte);
t = await outil("chercher", { quoi: "bloc", id: "*", x: 0, z: 0, rayon: 32, max: 3 });
verifie("chercher bloc * : le compte de tout, seuls les 3 plus proches écrits", !t.erreur && /résultats pour « \* » \(bloc\), les 3 plus proches/.test(t.texte) && t.texte.split("\n").filter((x) => x.startsWith("- ")).length === 3, t.texte);
t = await outil("chercher", { quoi: "objet", id: "string", x: 0, z: 0, rayon: 32 });
verifie("chercher objet : coffre et joueur", !t.erreur && /Total trouvé : 17/.test(t.texte) && /12 dans chest/.test(t.texte) && /5 sur le joueur Kenzo92/.test(t.texte), t.texte);
t = await outil("chercher", { quoi: "objet", id: "dragon_egg" });
verifie("chercher objet : jamais dans le coffre de l'Ender", !t.erreur && /Total trouvé : 0/.test(t.texte), t.texte);
{
  // Quarante joueurs de plus, dont un très gros : lus à plusieurs, six au plus (ce que Cloudflare ouvre par requête), rendus dans l'ordre.
  const m = JSON.parse(objets.get("principal/mondes/2.json").octets), vraiGet = SEAU.get, uuid = (i) => "20000000-0000-4000-8000-0000000000" + (10 + i);
  for (let i = 0; i < 40; i++) m.fichiers["world/players/data/" + uuid(i) + ".dat"] = fichier("principal", gzipSync(nbt({ Inventory: [{ Slot: B(0), id: "minecraft:elytra", count: i + 1 }] })));
  const gros = m.fichiers["world/players/data/" + uuid(20) + ".dat"];
  gros.t = 5e6;
  m.generation = 3; mettre("principal/mondes/3.json", m);
  let enVol = 0, pic = 0, seul = true;
  SEAU.get = async (k) => { const lourd = k.endsWith(gros.h); pic = Math.max(pic, ++enVol); if (lourd) seul = enVol === 1; await new Promise(setImmediate); if (lourd && enVol > 1) seul = false; enVol--; return vraiGet(k); };
  try { t = await outil("chercher", { quoi: "objet", id: "elytra", generation: 3 }); } finally { SEAU.get = vraiGet; objets.delete("principal/mondes/3.json"); }
  verifie("chercher objet, quarante joueurs : tous comptés, dans l'ordre", /Total trouvé : 820 /.test(t.texte) && [...t.texte.matchAll(/^- (\d+) sur le joueur/gm)].map((x) => +x[1]).join() === Array.from({ length: 40 }, (_, i) => i + 1).join(), t.texte);
  verifie("chercher objet, quarante joueurs : lus à plusieurs, six au plus, une grosse fiche seule", pic >= 2 && pic <= 6 && seul, [pic, seul]);
}
t = await outil("chercher", { quoi: "poi", id: "home", x: 0, z: 0 });
verifie("chercher poi : lit pris", !t.erreur && /home \(1 65 4\)/.test(t.texte) && /pris par un villageois/.test(t.texte), t.texte);
t = await outil("historique", { heures: 24 });
verifie("historique : deux hébergements (3 h d'écart) et qui a joué", !t.erreur && /générations 1 à 1/.test(t.texte) && /générations 2 à 2/.test(t.texte) && /Qui a joué[^\n]*\n- Kenzo92 : \d\d-\d\d \d\d:\d\d à \d\d:\d\d/.test(t.texte), t.texte.slice(-400));
t = await outil("differences", { de: 1, chunks: true });
verifie("differences : région et chunk réécrits, fiche du joueur", !t.erreur && /overworld region r\.0\.0/.test(t.texte) && /Chunks réécrits[^\n]*: 0,0/.test(t.texte) && /Kenzo92/.test(t.texte), t.texte);
t = await outil("morts");
verifie("morts (par cloudex-serveurs)", !t.erreur && /Kenzo92 : .*zombie/.test(t.texte), t.texte);
t = await outil("reperes");
verifie("reperes", !t.erreur && /Base \(maison\) : overworld 10 64 -20 · la vraie/.test(t.texte), t.texte);
t = await outil("fichiers", { dossier: "plugins/" });
verifie("fichiers : la clé est marquée secrète", !t.erreur && /key\.pem[^\n]*\[secret, illisible\]/.test(t.texte), t.texte);
t = await outil("fichier", { chemin: "plugins/Geyser-Spigot/key.pem" });
verifie("fichier : clé jamais lue", t.erreur && /jamais lu/.test(t.texte) && !/BEGIN/.test(t.texte), t.texte);
{
  const { nettoyer } = await import(depot + "/app/src/worker/mcp-outils.js"), { gunzip, motifEtoiles } = await import(depot + "/app/src/worker/mcp-monde.js");
  const fins = ["\n", "\r\n", "\r", "\u0085", "\u2028"].map((f) => nettoyer(["a: 1", "password:", "  secret-un", "b: 2"].join(f)));
  verifie("fichier : secret caché, quelle que soit la fin de ligne", fins.every((x) => !/secret-/.test(x) && /b: 2/.test(x)), fins);
  const bombe = gzipSync(new Uint8Array(20 * 1024 * 1024));
  verifie("fichier gonflé : refusé avant d'être ouvert en entier", (await gunzip(bombe).catch((e) => e.message)).includes?.("trop gros"));
  const debut = performance.now(), trouve = motifEtoiles("*a".repeat(3) + "*b").test("a".repeat(300));
  verifie("recherche : un motif plein d'étoiles ne bloque pas le Worker", !trouve && performance.now() - debut < 500);
}
t = await outil("fichier", { chemin: "plugins/Essai/config.yml" });
verifie("fichier : secrets cachés (fins de ligne Windows, blocs, listes, adresses), le reste gardé", !t.erreur && !/secret-/.test(t.texte) && /port: 25565/.test(t.texte) && /@base:3306/.test(t.texte), t.texte);
t = await outil("fichier", { chemin: "plugins/Essai/bloc-notes.yml" });
verifie("fichier : UTF-16 lu, secret caché", !t.erreur && !/secret-/.test(t.texte) && /password: \(caché\)\nport: 7/.test(t.texte), t.texte);
t = await outil("fichier", { chemin: "logs/latest.log" });
verifie("fichier : journal sans IP", !t.erreur && /logged in/.test(t.texte) && !/82\.66/.test(t.texte) && !/2a01:e0a/.test(t.texte), t.texte);
t = await outil("fichier", { chemin: "world/players/data/" + NOUSS + ".dat" });
verifie("fichier : NBT d'un joueur sans EnderItems", !t.erreur && /netherite_sword/.test(t.texte) && !/EnderItems|dragon_egg/.test(t.texte), t.texte);
t = await outil("fichier", { chemin: "world/dimensions/minecraft/overworld/region/r.0.0.mca" });
verifie("fichier : liste des chunks d'une région", !t.erreur && /1 chunk/.test(t.texte) && /0,0 /.test(t.texte), t.texte);
t = await outil("fichier", { chemin: "world/dimensions/minecraft/overworld/region/r.0.0.mca", chunk_x: 0, chunk_z: 0 });
verifie("fichier : NBT d'un chunk", !t.erreur && /block_entities/.test(t.texte), t.texte.slice(0, 300));
t = await outil("fichier", { chemin: "world/icon.png" });
verifie("fichier : image rendue en image", !t.erreur && t.contenu.some((c) => c.type === "image" && c.mimeType === "image/png"), t.contenu);
t = await outil("pals", { serveur: "principal", joueur: "x", espece: "Anubis" });
verifie("pals sur Minecraft : refusé proprement", t.erreur && /Palworld/.test(t.texte), t.texte);

// ------------------------------------------------------------------ renouvellement, coupure, révocation

r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons.refresh_token, client_id: claude } });
const jetons2 = r.j || {};
verifie("renouvellement : nouveaux jetons", r.statut === 200 && jetons2.access_token && jetons2.access_token !== ACCES && jetons2.refresh_token !== jetons.refresh_token, r.j);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons.refresh_token } });
verifie("ancien jeton de renouvellement : encore bon 2 min (réponse perdue)", r.statut === 200, r.j);
decalage += 3 * 60000;
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons2.refresh_token, client_id: "cx_autre" } });
verifie("renouvellement par un autre client : refusé", r.statut === 400, r.j);
decalage += 3600000;
r = await rpc("tools/list", null, { jeton: ACCES });
verifie("jeton d'accès expiré (1 h) : 401", r.statut === 401, r.statut);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons2.refresh_token } });
const jetons3 = r.j || {};
r = await rpc("tools/list", null, { jeton: jetons3.access_token });
verifie("après renouvellement : de nouveau servi", r.statut === 200 && r.j.result.tools.length === outils.length, r.j);

// Changement de code par l'admin : le serveur disparaît du compte.
const reg = JSON.parse(objets.get("registre/serveurs.json").octets);
reg.serveurs.principal.code = "NOUV-EAUC-ODE1";
mettre("registre/serveurs.json", reg);
decalage += 31000;
const autrePc = () => appel("/compte/retrouver", { methode: "POST", corps: { phrase, appli: "appli-essai-0002", codes: [CODES.principal] } }).then((x) => (x.j.codes || []).includes("NOUV-EAUC-ODE1"));
const tropTot = await autrePc();
r = await rpc("tools/call", { name: "serveurs", arguments: {} }, { jeton: jetons3.access_token });
verifie("code changé par l'admin : le serveur n'est plus lisible", r.statut === 200 && /Aucun serveur/.test(r.j.result.content[0].text), r.j);
r = await appel("/compte/synchro", { methode: "POST", corps: { phrase, appli: "appli-essai-0001", pseudo: "Kenzo92", codes: ["NOUV-EAUC-ODE1"] } });
decalage += 31000;
r = await rpc("tools/call", { name: "serveurs", arguments: {} }, { jeton: jetons3.access_token });
verifie("code changé : un autre PC du compte le reprend, seulement une fois qu'un PC du compte l'a", !tropTot && await autrePc(), tropTot);
verifie("l'appli se resynchronise avec le nouveau code : de retour", /Survie Lagon/.test(r.j.result.content[0].text), r.j);
// Synchro juste après un changement de code (registre encore gardé, moins de 30 s) : relu.
for (const code of ["ENCO-REUN-AUTR", "NOUV-EAUC-ODE1"]) {
  await rpc("tools/call", { name: "serveurs", arguments: {} }, { jeton: jetons3.access_token });
  reg.serveurs.principal.code = code;
  mettre("registre/serveurs.json", reg);
  r = await appel("/compte/synchro", { methode: "POST", corps: { phrase, appli: "appli-essai-0001", pseudo: "Kenzo92", codes: [code] } });
  verifie("synchro aussitôt après le code " + code + " : registre relu, serveur dans le compte", r.statut === 200 && r.j.serveurs.some((x) => x.id === "principal"), r.j);
}
// Registre effacé de R2 : la synchro d'une appli ne vide pas le compte.
objets.delete("registre/serveurs.json");
const premier = (cle) => appel("/compte/creer", { methode: "POST", entetes: { "X-Admin": cle }, corps: { appli: "appli-essai-0009", pseudo: "Kenzo92", codes: [] } });
r = await premier("cle-admin");
verifie("avant le premier serveur : la clé d'admin crée le compte, une autre non", r.statut === 200 && r.j.serveurs.length === 0 && (await premier("fausse")).statut === 403, r);
decalage += 31000;
r = await appel("/compte/synchro", { methode: "POST", corps: { phrase, appli: "appli-essai-0001", pseudo: "Tom", codes: ["NOUV-EAUC-ODE1"] } });
mettre("registre/serveurs.json", reg);
{
  const autrePc = await appel("/compte/synchro", { methode: "POST", corps: { phrase, appli: "appli-essai-0009", codes: [] } });
  verifie("registre effacé : 503 à la synchro, le compte garde ses serveurs", r.statut === 503 && autrePc.j.serveurs.some((x) => x.id === "principal"), [r, autrePc.j]);
}

r = await appel("/compte/synchro", { methode: "POST", corps: { phrase, appli: "appli-essai-0001", pseudo: "Kenzo92", codes: ["NOUV-EAUC-ODE1"] } });
const agents = r.j.agents;
verifie("Mon compte : agents reliés avec logo, dates et nombre de serveurs", agents.length >= 1 && agents.every((g) => g.nom === "Claude" && g.logo && g.logo.couleur === "#D97757" && g.relie > 0) && agents.some((g) => g.serveurs === 1), agents);
const cible = agents.find((g) => g.vu >= g.relie && g.serveurs === 1);
r = await appel("/compte/couper", { methode: "POST", corps: { phrase, agent: cible.id } });
verifie("Couper : l'agent quitte le compte", r.statut === 200 && !r.j.agents.some((g) => g.id === cible.id), r.j);
decalage += 31000;
const coupes = await Promise.all([jetons3.access_token].map((j) => rpc("tools/list", null, { jeton: j })));
verifie("Couper : ses jetons ne servent plus (30 s au plus)", coupes.every((x) => x.statut === 401), coupes.map((x) => x.statut));
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons3.refresh_token } });
verifie("Couper : plus de renouvellement", r.statut === 400, r.j);
r = await appel("/compte/couper", { methode: "POST", corps: { phrase: autre, agent: cible.id } });
verifie("Couper avec une autre phrase : refusé", r.statut === 404, r.j);

// Révocation (RFC 7009) d'un jeton de renouvellement : l'agent part.
b = await autoriserJusquauCode(phrase, ["principal"]);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "authorization_code", code: b.lien.searchParams.get("code"), client_id: claude, code_verifier: verificateur } });
const jetons4 = r.j;
r = await appel("/oauth/revoquer", { methode: "POST", formulaire: { token: jetons4.refresh_token } });
verifie("révocation : 200", r.statut === 200, r.statut);
r = await rpc("tools/list", null, { jeton: jetons4.access_token });
verifie("révocation : l'agent est coupé", r.statut === 401, r.statut);

// Un ancien jeton de renouvellement qui revient après le délai coupe l'agent.
b = await autoriserJusquauCode(phrase, ["principal"]);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "authorization_code", code: b.lien.searchParams.get("code"), client_id: claude, code_verifier: verificateur } });
const jetons5 = r.j;
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons5.refresh_token } });
const jetons6 = r.j;
decalage += 86400000;
await gardien.alarm();
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons5.refresh_token } });
verifie("ancien jeton de renouvellement : refusé après 2 min", r.statut === 400 && r.j.error === "invalid_grant", r.j);
r = await appel("/oauth/jeton", { methode: "POST", formulaire: { grant_type: "refresh_token", refresh_token: jetons6.refresh_token } });
verifie("ancien jeton revenu après 2 min : l'agent est coupé", r.statut === 400 && r.j.error === "invalid_grant", r.j);

// ------------------------------------------------------------------ autres agents

r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "Claude Code (cloudex)", redirect_uris: ["http://localhost/callback"] } });
const cc = r.j.client_id;
r = await appel("/autoriser" + qs(demande({ client_id: cc, redirect_uri: "http://localhost:53120/callback" })));
verifie("Claude Code (retour sur ce PC, port libre) : son nom, logo Claude, « Sur ce PC »", r.statut === 200 && /Relier Claude Code \(cloudex\) à Cloudex/.test(r.texte) && /#D97757/.test(r.texte) && /Sur ce PC/.test(r.texte), r.texte.slice(0, 300));
r = await appel("/autoriser" + qs(demande({ client_id: cc, redirect_uri: "http://localhost:53120/autre" })));
verifie("retour sur ce PC, autre chemin : refusé", r.statut === 400, r.statut);
r = await appel("/autoriser" + qs(demande({ client_id: DOC_AGENT, redirect_uri: "https://agent.exemple.net/retour" })));
verifie("document client (CIMD) d'un inconnu qui se dit Claude : domaine affiché, pas le logo de Claude", r.statut === 200 && /agent\.exemple\.net/.test(r.texte) && !/#D97757/.test(r.texte) && /class="initiale"/.test(r.texte), r.texte.slice(0, 400));
r = await appel("/autoriser" + qs(demande({ client_id: "https://faux.exemple.net/c.json", redirect_uri: "https://faux.exemple.net/r" })));
verifie("document client dont client_id ne correspond pas : refusé", r.statut === 400 && /Agent inconnu/.test(r.texte), r.statut);
r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "Cursor", redirect_uris: ["cursor://anysphere.cursor-retrieval/oauth/user-cloudex/callback"] } });
r = await appel("/autoriser" + qs(demande({ client_id: r.j.client_id, redirect_uri: "cursor://anysphere.cursor-retrieval/oauth/user-cloudex/callback" })));
verifie("Cursor (schéma d'appli) : reconnu", r.statut === 200 && /Relier Cursor à Cloudex/.test(r.texte), r.texte.slice(0, 300));
for (const [nom, retour, titre, statut = 201] of [
  ["Cline", "vscode://saoudrizwan.claude-dev/oauth/callback", "Cline"],
  ["Visual Studio Code", "https://vscode.dev/redirect", "Visual Studio Code"],
  ["ChatGPT", "https://chatgpt.com/connector_platform_oauth_redirect", "ChatGPT"],
  ["Mon appli", "com.exemple.appli:/retour", "Mon appli"],
  ["Mon site à moi", "https://site.exemple.net/r", "Mon site à moi"],
  ["Claude", "inconnue://retour", "inconnue"],
  ["Cl\u0430ude", "https://site.exemple.net/r", "site.exemple.net"],
  ["C1aude", "https://site.exemple.net/r", "site.exemple.net"],
  ["n8n", "https://atelier.app.n8n.cloud/rest/oauth2-credential/callback", "atelier.app.n8n.cloud"],
  ["n8n", "https://oauth.n8n.cloud/oauth2/callback", "n8n"],
  ["Appli", "appli:retour", "", 400],
  ["Appli", "appli://ouvrir/https://site.exemple.net/", "", 400],
  ["Appli", " https://site.exemple.net/", "", 400],
  ["Appli", "ht\ttps://site.exemple.net/", "", 400],
]) {
  r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: nom, redirect_uris: [retour] } });
  const inscrit = r.statut;
  if (inscrit === 201) r = await appel("/autoriser" + qs(demande({ client_id: r.j.client_id, redirect_uri: retour })));
  verifie("agent « " + nom + " » qui revient à " + JSON.stringify(retour) + " : " + (titre || "refusé"), inscrit === statut && (!titre || r.texte.includes("<h1>Relier " + titre + " à Cloudex</h1>")), (/<h1>.*/.exec(r.texte) || [inscrit])[0]);
}
r = await appel("/oauth/inscription", { methode: "POST", corps: { client_name: "x".repeat(200000), redirect_uris: ["https://site.exemple.net/r"] } });
verifie("inscription de plus de 64 Ko : refusée", r.statut === 400, r.statut);

// ------------------------------------------------------------------ pages, images, empreintes, ménage

r = await appel("/");
verifie("accueil : adresse MCP", r.statut === 200 && r.texte.includes(O + "/mcp"), r.statut);
r = await W.fetch(new Request(O + "/jeux/minecraft.png"), env, {});
const png = Buffer.from(await r.arrayBuffer());
verifie("logo Minecraft servi", r.status === 200 && r.headers.get("Content-Type") === "image/png" && png.subarray(1, 4).toString() === "PNG", r.status);
r = await W.fetch(new Request(iconeAnnoncee ? iconeAnnoncee.src : O + "/rien"), env, {});
const icone = Buffer.from(await r.arrayBuffer());
const fav = await W.fetch(new Request(O + "/favicon.ico"), env, {});
const ico = Buffer.from(await fav.arrayBuffer());
verifie("icône de Cloudex : annoncée dans serverInfo et servie à tous (PNG, favicon.ico)", r.status === 200 && icone.subarray(1, 4).toString() === "PNG" && r.headers.get("Cross-Origin-Resource-Policy") === "cross-origin"
  && fav.status === 200 && fav.headers.get("Content-Type") === "image/x-icon" && ico.readUInt16LE(2) === 1 && ico.readUInt16LE(4) === 3, [iconeAnnoncee, r.status, fav.status]);
const tout = JSON.stringify([...stock]);
verifie("Gardien : ni phrase, ni code, ni jeton en clair", ![phrase, sansAccent(phrase), "ABCDEFGHJKLM", "NOUVEAUCODE1", jetons.access_token, jetons.refresh_token, code].some((x) => tout.includes(x)), "");

decalage += 95 * 86400000;
await gardien.alarm();
const restants = [...stock.keys()].filter((k) => /^[gaort]:/.test(k));
verifie("ménage après 95 jours : jetons, codes et agents partis", restants.length === 0, restants);
verifie("ménage : prochaine alarme dans un jour", alarme > Date.now() && alarme - Date.now() <= 86400000, alarme);
r = await appel("/compte/synchro", { methode: "POST", corps: { phrase, appli: "appli-essai-0001", codes: ["NOUV-EAUC-ODE1"] } });
verifie("le compte, lui, reste", r.statut === 200 && r.j.agents.length === 0, r.j);

// Trop de phrases fausses : le réseau qui les envoie est bloqué une heure, les autres non ; venues de
// beaucoup de réseaux à la fois, tout le monde l'est 10 min, sauf un compte déjà ouvert depuis ce réseau.
const fausse = (i) => MOTS[i % 50] + " " + MOTS[(i * 7) % 900] + " " + MOTS[(i * 13) % 900] + " " + MOTS[(i * 31) % 900];
const depuis = (ip, ph) => appel("/compte/synchro", { methode: "POST", entetes: { "CF-Connecting-IP": ip }, corps: { phrase: ph, appli: "appli-essai-0001", codes: [] } });
for (let i = 0; i < 20; i++) await depuis("192.88.99." + (i % 5), fausse(i));
r = await depuis("192.88.99.200", phrase);
verifie("20 phrases fausses d'un même réseau : lui seul bloqué", r.statut === 429, r.j);
for (let i = 0; i < 20; i++) await depuis("203.0.113." + (i % 5), fausse(i));
r = await depuis("203.0.113.200", phrase);
verifie("20 phrases fausses de son propre réseau : un compte qui s'y est déjà ouvert passe", r.statut === 200, r.j);
r = await depuis("198.51.100.7", phrase);
verifie("un autre réseau passe", r.statut === 200, r.j);
decalage += 61 * 60000;
r = await depuis("192.88.99.200", phrase);
verifie("une heure plus tard : rouvert", r.statut === 200, r.j);
for (let i = 0; i < 1000; i++) await depuis("10." + (i % 250) + "." + Math.floor(i / 250) + ".1", fausse(i));
r = await depuis("192.0.2.7", phrase);
verifie("1000 phrases fausses de 1000 réseaux en 10 min : bonne phrase d'un nouveau réseau bloquée", r.statut === 429, r.j);
r = await depuis("198.51.100.7", fausse(3));
verifie("… et phrase fausse d'un réseau connu aussi, même réponse", r.statut === 429, r.j);
r = await depuis("198.51.100.7", phrase);
verifie("… mais pas le compte déjà ouvert depuis ce réseau", r.statut === 200, r.j);
decalage += 11 * 60000;
r = await depuis("192.0.2.7", phrase);
verifie("10 min plus tard : rouvert", r.statut === 200, r.j);

// Phrase changée : l'ancienne, les autres PC et les agents n'ouvrent plus rien ; une réponse perdue redonne la même.
{
  const changer = (graine) => appel("/compte/changer", { methode: "POST", corps: { phrase: vieille, graine, appli: "appli-essai-0101", pseudo: "Tom", codes: [CODES.pal] } });
  const vieille = (await appel("/compte/creer", { methode: "POST", corps: { appli: "appli-essai-0101", pseudo: "Tom", codes: [CODES.pal] } })).j.phrase;
  await appel("/compte/synchro", { methode: "POST", corps: { phrase: vieille, appli: "appli-essai-0102", codes: ["NOUV-EAUC-ODE1"] } });
  const G = "0123456789abcdef".repeat(2), sans = await changer("court"), un = await changer(G), deux = await changer(G), autre = await changer("f".repeat(32));
  const morte = await appel("/compte/synchro", { methode: "POST", corps: { phrase: vieille, appli: "appli-essai-0102", codes: [] } });
  verifie("changer la phrase : 4 mots neufs, les serveurs de tous les PC, la même si on redemande", sans.statut === 400 && un.statut === 200 && un.j.phrase.split(" ").length === 4 && un.j.phrase !== vieille && un.j.codes.length === 2 && deux.j.phrase === un.j.phrase, [sans, un, deux]);
  verifie("phrase changée : l'ancienne n'ouvre plus aucun compte, même pour en changer", morte.statut === 404 && autre.statut === 404 && (await appel("/compte/synchro", { methode: "POST", corps: { phrase: un.j.phrase, appli: "appli-essai-0101", codes: [CODES.pal] } })).statut === 200, [morte, autre]);
}
// PC reconnu après une réinstallation : il reprend sa boîte ; ni un autre PC, ni une phrase changée depuis.
{
  const poste = (c, corps) => appel("/compte/" + c, { methode: "POST", corps }), PC = "ab".repeat(32), boite = "Ym9pdGUtZXNzYWk=".repeat(3);
  const phrase = (await poste("creer", { appli: "appli-essai-0201", pseudo: "Tom", codes: [CODES.pal] })).j.phrase;
  const range = (id, b) => poste("synchro", { phrase, appli: "appli-essai-0201", codes: [CODES.pal], pc: { id, boite: b } });
  await range("court", boite); await range(PC, boite);
  const la = await poste("reprendre", { id: PC }), autre = await poste("reprendre", { id: "cd".repeat(32) }), court = await poste("reprendre", { id: "court" });
  verifie("PC connu : sa boîte ; autre PC : rien", la.j.boite === boite && !la.j.phrase && autre.statut === 404 && court.statut === 404, [la, autre, court]);
  await poste("changer", { phrase, graine: "0123456789abcdef".repeat(2), appli: "appli-essai-0202", codes: [] });
  verifie("phrase changée ailleurs : ce PC n'est plus reconnu", (await poste("reprendre", { id: PC })).statut === 404);
}
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
