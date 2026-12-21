if (!crypto.subtle.timingSafeEqual) crypto.subtle.timingSafeEqual = (a, b) => { const x = new Uint8Array(a.buffer ? a.buffer.slice(a.byteOffset, a.byteOffset + a.byteLength) : a), y = new Uint8Array(b.buffer ? b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength) : b); if (x.length !== y.length) throw new TypeError("longueurs"); let d = 0; for (let i = 0; i < x.length; i++) d |= x[i] ^ y[i]; return d === 0; };
// Banc : repères sans code pour une connexion reconnue (site/worker.js → survie-gifi en mémoire).
// node banc-reperes.mjs <dépôt>
const [, , depot] = process.argv;
const mod = await import(depot + "/app/src/worker/survie-gifi.js");
import { readFileSync, writeFileSync, mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
const dossier = mkdtempSync(tmpdir() + "/banc-reperes-");
writeFileSync(dossier + "/site.mjs", readFileSync(depot + "/site/worker.js", "utf8").replace(/import (\w+) from "\.\/[^"]+";/g, (_, n) => `const ${n} = "<page ${n}>";`));
const site = (await import(dossier + "/site.mjs")).default;
const W = mod.default, Coordinateur = mod.Coordinateur;
const objets = new Map();
const SEAU = {
  get: async (k) => objets.has(k) ? { text: async () => String(objets.get(k)), json: async () => JSON.parse(objets.get(k)), arrayBuffer: async () => new TextEncoder().encode(objets.get(k)).buffer, body: null } : null,
  put: async (k, v) => { objets.set(k, typeof v === "string" ? v : v instanceof ArrayBuffer || ArrayBuffer.isView(v) ? new TextDecoder().decode(v) : String(v)); },
  head: async (k) => objets.has(k) ? {} : null, delete: async (k) => { objets.delete(k); }, list: async ({ prefix = "" } = {}) => ({ objects: [...objets.keys()].filter(k => k.startsWith(prefix)).map(key => ({ key })), truncated: false }),
};
const instances = new Map();
const env = { SEAU, ADMIN: "admin-test", DOMAINE: "exemple.fr", ZONE_DNS: "zone-essai", SITE: "https://cloudex.exemple.fr", CLE_SITE: "secret-site" };
env.COORD = { idFromName: (n) => n, get: (id) => { if (!instances.has(id)) { const st = new Map();
  instances.set(id, new Coordinateur({ storage: { get: async k => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } } }, env)); }
  const o = instances.get(id); return { fetch: (r) => o.fetch(r) }; } };
objets.set("registre/serveurs.json", JSON.stringify({ serveurs: { "petit-bois": { nom: "Petit Bois", code: "CODEPAL99", relais: "e2" },
  "pal": { nom: "Palpagos", jeu: "palworld", code: "CODEPALWO1" }, "cache": { nom: "Caché", code: "CODECACHE1", prive: true }, "autre": { nom: "Autre", code: "CODEAUTRE1" } },
  relais: { hote: "203.0.113.10", dns: "relais.exemple.fr", port: 2333, cle: "x", emplacements: { e2: { jeton: "0".repeat(32), java: 25602, bedrock: 19202 } } } }));
const envSite = { CLE_SITE: "secret-site", JEU: { fetch: (r) => W.fetch(r, env, {}) } };
let ok = 0, ko = 0;
const verifie = (n, c, d) => { if (c) { ok++; console.log("OK   ", n); } else { ko++; console.log("ECHEC", n, String(JSON.stringify(d)).slice(0, 300)); } };
const viaSite = async (ip, chemin, corps, e = envSite) => { const r = await site.fetch(new Request("https://cloudex.exemple.fr" + chemin, { method: corps ? "POST" : "GET", headers: { "CF-Connecting-IP": ip, "content-type": "application/json", ...(corps ? { "Origin": "https://cloudex.exemple.fr" } : {}) }, body: corps ? JSON.stringify(corps) : undefined }), e, {}); return { statut: r.status, j: await r.json() }; };
const repere = { nom: "Maison", type: "maison", dim: "overworld", x: 10, y: 64, z: -20 };

// L'appli se signale (jeton) depuis une IPv6
let r = await W.fetch(new Request("https://banc/acces/jeton", { method: "POST", headers: { "x-code": "CODEPAL99", "cf-connecting-ip": "2a01:e0a:1f2:3450:1111:2222:3333:4444", "content-type": "application/json" }, body: JSON.stringify({ pseudo: "Kenzo92" }) }), env, {});
verifie("jeton donné", r.status === 200, await r.clone().json());
r = await viaSite("2a01:e0a:1f2:3450:aaaa::5", "/api/reperes/droit?id=petit-bois");
verifie("même /64 IPv6 reconnu", r.j.reconnu === true, r.j);
r = await viaSite("2a01:e0a:1f2:3451::5", "/api/reperes/droit?id=petit-bois");
verifie("autre /64 pas reconnu", r.j.reconnu === false, r.j);
r = await viaSite("9.9.9.9", "/api/reperes/droit?id=petit-bois");
verifie("inconnu IPv4 pas reconnu", r.j.reconnu === false, r.j);
r = await viaSite("2a01:e0a:1f2:3450::9", "/api/reperes", { id: "petit-bois", action: "ajouter", repere, par: "Kenzo92" });
verifie("ajout sans code, connexion reconnue", r.statut === 200 && r.j.ok, r);
r = await viaSite("9.9.9.9", "/api/reperes", { id: "petit-bois", action: "ajouter", repere, par: "Pirate" });
verifie("ajout sans code refusé pour un inconnu", r.statut === 403 && r.j.erreur === "code", r);
r = await viaSite("9.9.9.9", "/api/reperes", { id: "petit-bois", code: "CODEPAL99", action: "ajouter", repere: { ...repere, nom: "Ferme" }, par: "Ami" });
verifie("ajout avec code toujours possible", r.statut === 200 && r.j.ok, r);
r = await viaSite("9.9.9.9", "/api/reperes", { id: "petit-bois", code: "MAUVAISCODE", action: "ajouter", repere, par: "Pirate" });
verifie("mauvais code refusé", r.statut === 403, r);
const liste = JSON.parse(objets.get("petit-bois/reperes.json") || "{}");
verifie("deux repères enregistrés", JSON.stringify(liste).includes("Maison") && JSON.stringify(liste).includes("Ferme"), liste);
const hist = [...objets.keys()].filter(k => k.startsWith("petit-bois/reperes-historique/"));
verifie("version d'avant gardée dans l'historique", hist.length === 1 && objets.get(hist[0]).includes("Maison") && !objets.get(hist[0]).includes("Ferme"), hist);
// Sans le secret : rien
r = await W.fetch(new Request("https://banc/site/reconnu?id=petit-bois", { headers: { "x-ip-visiteur": "2a01:e0a:1f2:3450::9" } }), env, {});
verifie("survie-gifi /site sans secret : 403", r.status === 403, r.status);
r = await W.fetch(new Request("https://banc/site/reperes", { method: "POST", headers: { "x-site-cle": "faux", "x-ip-visiteur": "2a01:e0a:1f2:3450::9" }, body: JSON.stringify({ id: "petit-bois", action: "ajouter", repere }) }), env, {});
verifie("survie-gifi /site mauvais secret : 403", r.status === 403, r.status);
r = await viaSite("2a01:e0a:1f2:3450::9", "/api/reperes/droit?id=petit-bois", null, { JEU: envSite.JEU });
verifie("site sans CLE_SITE : pas reconnu", r.j.reconnu === false, r.j);
r = await viaSite("2a01:e0a:1f2:3450::9", "/api/reperes", { id: "petit-bois", action: "ajouter", repere }, { JEU: envSite.JEU });
verifie("site sans CLE_SITE : ajout sans code refusé", r.statut === 403, r);
r = await viaSite("2a01:e0a:1f2:3450::9", "/api/reperes/droit?id=inexistant");
verifie("serveur inconnu : pas reconnu", r.j.reconnu === false, r.j);
// Faux X-Forwarded-For d'un visiteur ordinaire : ignoré
r = await site.fetch(new Request("https://cloudex.exemple.fr/api/reperes/droit?id=petit-bois", { headers: { "CF-Connecting-IP": "9.9.9.9", "X-Forwarded-For": "2a01:e0a:1f2:3450::9" } }), envSite, {});
verifie("X-Forwarded-For forgé ignoré", (await r.json()).reconnu === false, "");
// Un pseudo refusé n'entre pas, même depuis une IP où une appli s'est signalée
const entree = async (pseudo, ip) => (await (await W.fetch(new Request("https://banc/relais/entree", { method: "POST", headers: { "cf-connecting-ip": "203.0.113.10", "content-type": "application/json" }, body: JSON.stringify({ port: 25602, pseudo, ip }) }), env, {})).json());
r = await W.fetch(new Request("https://banc/acces/jeton", { method: "POST", headers: { "x-code": "CODEPAL99", "cf-connecting-ip": "5.5.5.5", "content-type": "application/json" }, body: "{}" }), env, {});
let e = await entree("Pote", "5.5.5.5");
verifie("même IP qu'une appli : entre", e.entre === true, e);
await W.fetch(new Request("https://banc/acces/decider", { method: "POST", headers: { "x-code": "CODEPAL99", "content-type": "application/json" }, body: JSON.stringify({ pseudo: "Gêneur", decision: "refuser", par: "Kenzo92" }) }), env, {});
e = await entree("Geneur", "5.5.5.5");
await W.fetch(new Request("https://banc/acces/decider", { method: "POST", headers: { "x-code": "CODEPAL99", "content-type": "application/json" }, body: JSON.stringify({ pseudo: "Geneur", decision: "refuser", par: "Kenzo92" }) }), env, {});
e = await entree("Geneur", "5.5.5.5");
verifie("refusé reste dehors malgré l'appli sur son IP", e.entre === false && e.raison === "refuse", e);
// Une écriture de repères ne vient que de la page elle-même : corps en JSON et origine égale à
// l'adresse servie (cloudex.exemple.fr, ou l'adresse du serveur relayée par Caddy depuis le VPS).
const poster = async (entetes) => {
  const r = await site.fetch(new Request("https://cloudex.exemple.fr/api/reperes", { method: "POST", headers: { "CF-Connecting-IP": "2a01:e0a:1f2:3450::9", ...entetes },
    body: JSON.stringify({ id: "petit-bois", action: "ajouter", repere: { ...repere, nom: "Origine" } }) }), envSite, {});
  return { statut: r.status, j: await r.json().catch(() => ({})) };
};
const refuse = (r) => r.statut === 400 && r.j.erreur === "origine";
r = await poster({ "content-type": "text/plain", "Origin": "https://exemple.com" });
verifie("autre site, formulaire simple : refusé", refuse(r), r);
r = await poster({ "content-type": "application/json", "Origin": "https://exemple.com" });
verifie("autre site, JSON : refusé", refuse(r), r);
r = await poster({ "content-type": "text/plain", "Origin": "https://cloudex.exemple.fr" });
verifie("bonne origine, corps pas en JSON : refusé", refuse(r), r);
r = await poster({ "content-type": "application/json" });
verifie("sans origine : refusé", refuse(r), r);
r = await poster({ "content-type": "application/json", "Origin": "null" });
verifie("origine « null » : refusé", refuse(r), r);
r = await poster({ "content-type": "application/json", "Origin": "https://pirate.exemple.com", "X-Cloudex-Hote": "pirate.exemple.com" });
verifie("X-Cloudex-Hote forgé par un visiteur : refusé", refuse(r), r);
const parCaddy = { "CF-Connecting-IP": "203.0.113.10", "X-Forwarded-For": "2a01:e0a:1f2:3450::9", "X-Cloudex-Hote": "petit-bois.exemple.fr", "content-type": "application/json" };
r = await poster({ ...parCaddy, "Origin": "https://cloudex.exemple.fr" });
verifie("à l'adresse du serveur, origine d'une autre adresse : refusé", refuse(r), r);
verifie("aucun refus n'a écrit de repère", !String(objets.get("petit-bois/reperes.json")).includes("Origine"), "");
r = await poster({ ...parCaddy, "Origin": "https://petit-bois.exemple.fr" });
verifie("à l'adresse du serveur (par Caddy), même origine : accepté", r.statut === 200 && r.j.ok === true, r);
r = await poster({ "content-type": "application/json; charset=utf-8", "Origin": "https://cloudex.exemple.fr" });
verifie("cloudex.exemple.fr, même origine : accepté", r.statut === 200 && r.j.ok === true, r);
// « Mes serveurs » : les serveurs publics où la connexion est reconnue, rien d'autre.
const signaler = (code, ip) => W.fetch(new Request("https://banc/acces/jeton", { method: "POST", headers: { "x-code": code, "cf-connecting-ip": ip, "content-type": "application/json" }, body: "{}" }), env, {});
await signaler("CODEPALWO1", "2a01:e0a:1f2:3450:1111:2222:3333:4444");
await signaler("CODECACHE1", "2a01:e0a:1f2:3450:1111:2222:3333:4444");
await signaler("CODEAUTRE1", "8.8.4.4");
r = await viaSite("2a01:e0a:1f2:3450::77", "/api/mes-serveurs");
const ids = (r.j.serveurs || []).map((x) => x.id).sort().join(",");
verifie("mes serveurs : ceux de cette connexion, sans le privé", ids === "pal,petit-bois", r.j);
verifie("mes serveurs : nom et jeu, sans code", r.j.serveurs.some((x) => x.id === "pal" && x.nom === "Palpagos" && x.jeu === "palworld") && !/CODE/.test(JSON.stringify(r.j)), r.j);
r = await viaSite("9.9.9.9", "/api/mes-serveurs");
verifie("mes serveurs : connexion inconnue, liste vide", r.statut === 200 && r.j.serveurs.length === 0, r.j);
r = await viaSite("2a01:e0a:1f2:3450::77", "/api/mes-serveurs", null, { JEU: envSite.JEU });
verifie("mes serveurs : site sans CLE_SITE, liste vide", r.j.serveurs.length === 0, r.j);
r = await W.fetch(new Request("https://banc/site/mes-serveurs", { headers: { "x-ip-visiteur": "2a01:e0a:1f2:3450::77" } }), env, {});
verifie("survie-gifi /site/mes-serveurs sans secret : 403", r.status === 403, r.status);
// Inventaire en direct envoyé par le plugin (code du serveur), lu par le site.
const U = "0a1b2c3d-1111-4222-8333-444455556666";
const envoyer = (code, salon, corps) => W.fetch(new Request("https://banc/inventaire", { method: "POST", headers: { "x-code": code, "x-salon": salon, "content-type": "application/json" }, body: JSON.stringify(corps) }), env, {});
const inv = { uuid: U, nom: "Kenzo92", envoi: 2000, inventaire: [{ slot: 0, id: "netherite_sword", n: 1, ench: [["sharpness", 5]], repare: 3 }, { slot: 99, id: "dirt", n: 1 }, { slot: 1, id: "<script>", n: 1 }], equipement: { head: { id: "diamond_helmet", n: 1 } }, ender: [{ slot: 0, id: "diamond", n: 64 }] };
r = await envoyer("CODEPAL99", "petit-bois", inv);
verifie("inventaire : reçu avec le code du serveur", r.status === 200, await r.clone().json());
const garde = JSON.parse(objets.get("petit-bois/inventaires/" + U + ".json") || "{}");
verifie("inventaire : cases hors inventaire et id bizarres écartés, Ender jamais gardé", garde.inventaire && garde.inventaire.length === 1 && garde.inventaire[0].repare === 3 && !("ender" in garde), garde);
r = await envoyer("CODEPAL99", "petit-bois", { ...inv, envoi: 1000, inventaire: [] });
verifie("inventaire : un envoi plus ancien ne remplace pas le récent", JSON.parse(objets.get("petit-bois/inventaires/" + U + ".json")).inventaire.length === 1, await r.clone().json());
r = await envoyer("MAUVAISCODE", "petit-bois", inv);
verifie("inventaire : mauvais code refusé", r.status === 401, r.status);
r = await envoyer("CODEPALWO1", "pal", inv);
verifie("inventaire : pas pour Palworld", r.status === 404, r.status);
r = await viaSite("9.9.9.9", "/api/inventaire?id=petit-bois&uuid=" + U);
verifie("inventaire : lu par le site", r.statut === 200 && r.j.inventaire[0].id === "netherite_sword" && r.j.nom === "Kenzo92", r.j);
r = await viaSite("9.9.9.9", "/api/inventaire?id=petit-bois&uuid=00000000-0000-0000-0000-000000000000");
verifie("inventaire : joueur sans envoi, 404", r.statut === 404, r);
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
