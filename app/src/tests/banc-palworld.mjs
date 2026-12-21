// Banc Palworld du Worker survie-gifi : R2 et Durable Objects en mémoire, un vrai monde Palworld
// publié comme le ferait l'appli, puis lu par /public/joueurs. Aucun réseau.
// Usage : node --import <wasm-loader.mjs> banc-palworld.mjs <dépôt>/app/src/worker/survie-gifi.js <dossier du monde>
// (wasm-loader.mjs : import de ooz.wasm en WebAssembly.Module comme dans un Worker, voir build-et-tests.)
import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { gzipSync } from "node:zlib";
import { createHash } from "node:crypto";
const [, , chemin, dossier] = process.argv;
const mod = await import(chemin);
const W = mod.default, Coordinateur = mod.Coordinateur;
const objets = new Map();
const flux = (v) => new Response(v).body;
const SEAU = {
  async get(k) { if (!objets.has(k)) return null; const v = objets.get(k);
    return { body: flux(v), size: v.length, async text() { return typeof v === "string" ? v : new TextDecoder().decode(v); },
      async json() { return JSON.parse(await this.text()); }, async arrayBuffer() { return v; } }; },
  async head(k) { return objets.has(k) ? { key: k, size: 1 } : null; },
  async put(k, v) { objets.set(k, v); return { key: k }; },
  async delete(k) { objets.delete(k); },
  async list({ prefix = "" } = {}) { return { objects: [...objets.keys()].filter((k) => k.startsWith(prefix)).map((key) => ({ key })), truncated: false }; },
};
const instances = new Map();
const env = { SEAU, ADMIN: "admin-test", DOMAINE: "exemple.fr", ZONE_DNS: "zone-essai", SITE: "https://cloudex.exemple.fr" };
env.COORD = {
  idFromName: (n) => n,
  get: (id) => { if (!instances.has(id)) { const st = new Map();
      const ctx = { storage: { get: async (k) => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } }, blockConcurrencyWhile: (f) => f() };
      instances.set(id, new Coordinateur(ctx, env)); }
    const o = instances.get(id); return { fetch: (r) => o.fetch(r) }; },
};
let ok = 0, ko = 0;
async function appel(c, { methode = "GET", entetes = {}, corps } = {}) {
  const r = await W.fetch(new Request("https://banc" + c, { method: methode, headers: { "content-type": "application/json", ...entetes },
    body: corps ? JSON.stringify(corps) : undefined }), env, {});
  return { statut: r.status, j: await r.json().catch(() => null) };
}
function verifie(nom, cond, detail) { if (cond) { ok++; console.log("OK  ", nom); } else { ko++; console.log("ECHEC", nom, JSON.stringify(detail).slice(0, 400)); } }

const MONDE = "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5F";
let r = await appel("/admin/serveur", { methode: "POST", entetes: { "x-admin": "admin-test" },
  corps: { id: "palworld", nom: "Palworld", nouveau: true, jeu: "palworld", palworld: { monde: MONDE } } });
verifie("admin crée le serveur Palworld", r.statut === 200, r);
r = await appel("/admin/serveur", { methode: "POST", entetes: { "x-admin": "admin-test" },
  corps: { id: "palworld2", nom: "P2", nouveau: true, jeu: "palworld", playit: "cle" } });
verifie("Palworld sans playit", r.statut === 400 && r.j.erreur === "palworld-relais", r);
r = await appel("/admin/serveurs", { entetes: { "x-admin": "admin-test" } });
const s = r.j.serveurs.palworld;
verifie("registre : jeu, monde, mot de passe", s && s.jeu === "palworld" && s.palworld.monde === MONDE && !!s.palworld.motDePasse, s);
const qui = { "x-code": s.code };
r = await appel("/serveur", { entetes: qui });
verifie("/serveur donne le mot de passe aux détenteurs du code", r.statut === 200 && r.j.palworld && r.j.palworld.motDePasse === s.palworld.motDePasse, r.j);
r = await appel("/public/serveur?id=palworld");
verifie("vue publique sans mot de passe", r.statut === 200 && !JSON.stringify(r.j).includes(s.palworld.motDePasse), r.j);

// Monde : chaque fichier gzippé sous le sha256 de son contenu, comme l'appli.
const fichiers = {};
function parcourir(rel) {
  for (const e of readdirSync(join(dossier, rel), { withFileTypes: true })) {
    const rr = rel ? rel + "/" + e.name : e.name;
    if (e.isDirectory()) { if (e.name !== "backup") parcourir(rr); continue; }
    const b = readFileSync(join(dossier, rr));
    const h = createHash("sha256").update(b).digest("hex");
    objets.set("palworld/objets/" + h, new Uint8Array(gzipSync(b)));
    fichiers[rr] = { h, t: b.length };
  }
}
parcourir("");
r = await appel("/prendre", { methode: "POST", entetes: qui, corps: { machine: "pc-hote", pseudo: "nouss" } });
const jeton = r.j && r.j.jeton;
verifie("nouss prend la main", !!jeton, r);
r = await appel("/monde", { methode: "POST", entetes: qui, corps: { jeton, base: 0, fichiers } });
verifie("génération 1 publiée", r.statut === 200 && r.j.generation === 1, r);

const t0 = performance.now();
r = await appel("/public/joueurs?id=palworld");
const ms = Math.round(performance.now() - t0);
const j = r.j || {};
verifie("lecture en " + ms + " ms", r.statut === 200 && j.jeu === "palworld", r.statut);
verifie("jour 705", j.jour === 705, j.jour);
verifie("2 joueurs niveau 80", j.joueurs && j.joueurs.length === 2 && j.joueurs.every((x) => x.niveau === 80), j.joueurs && j.joueurs.map((x) => [x.nom, x.niveau]));
const par = Object.fromEntries((j.joueurs || []).map((x) => [x.nom, x]));
verifie("pals : nouss 489, KenzoPD 345, 870 en tout", par.nouss && par.nouss.pals === 489 && par.KenzoPD.pals === 345 && j.pals.total === 870, j.pals && j.pals.total);
verifie("plateformes Steam / PS5", par.nouss && par.nouss.plateforme === "Steam" && par.KenzoPD.plateforme === "PS5", [par.nouss && par.nouss.plateforme]);
verifie("guilde Salutation, 2 membres, 4 bases", j.guildes && j.guildes[0] && j.guildes[0].nom === "Salutation" && j.guildes[0].membres.length === 2 && j.guildes[0].bases === 4, j.guildes);
verifie("bases : 221, 295, 1097, 2604 objets", j.bases && JSON.stringify(j.bases.map((b) => b.objets).sort((a, b) => a - b)) === "[221,295,1097,2604]", j.bases);
verifie("4486 constructions", j.constructions && j.constructions.total === 4486, j.constructions);
verifie("paldex de nouss : 113 espèces", par.nouss && par.nouss.paldex.length === 113, par.nouss && par.nouss.paldex.length);
verifie("aucune clé du monde ni mot de passe", !JSON.stringify(j).includes(s.palworld.motDePasse) && !JSON.stringify(j).includes(s.code), "");
verifie("la liste ne porte pas les fiches", !("fiches" in j) && !JSON.stringify(j).includes("inventaire"), Object.keys(j));

// Fiche d'un joueur (/public/joueur) : pals comme en jeu, inventaire, statut.
r = await appel("/public/joueur?id=palworld&uuid=AB04E333000000000000000000000000");
const f = r.j || {};
verifie("fiche de nouss", r.statut === 200 && f.uid === "AB04E333000000000000000000000000", r.statut);
verifie("équipe de nouss : 4 pals aux places 0, 1, 3, 4", f.equipe && JSON.stringify(f.equipe.map((p) => p.place)) === "[0,1,3,4]", f.equipe && f.equipe.map((p) => p.place));
const eid = f.equipe && f.equipe[0];
verifie("Eidrolon alpha niv. 78, 4 passifs nommés, 3 attaques", eid && eid.espece === "GhostDragon" && eid.alpha && eid.niveau === 78 && eid.passifs.length === 4 && eid.passifs.every((x) => x.nom) && eid.attaques.length === 3 && eid.attaques.every((x) => x.nom && x.puissance), eid);
verifie("stats calculées", eid && eid.stats && eid.stats.pv > 1000 && eid.stats.attaque > 100, eid && eid.stats);
verifie("meilleurs pals hors de l'équipe", f.meilleurs && f.meilleurs.length > 0 && f.meilleurs.length <= 8, f.meilleurs && f.meilleurs.length);
const inv = f.inventaire || {};
verifie("inventaire : 42 places, 15 220 136 pièces d'or", inv.sac && inv.sac.places === 42 && inv.argent === 15220136, inv.argent);
verifie("armure : 9 pièces nommées, 6 places d'armes", inv.armure && inv.armure.objets.length === 9 && inv.armure.objets.every((o) => o.nom && o.icone) && inv.placesArmes === 6, inv.armure && inv.armure.objets.map((o) => o.id));
verifie("statut : 17 points", f.statuts && f.statuts.length === 17, f.statuts && f.statuts.length);
r = await appel("/public/joueur?id=palworld&uuid=pas-un-uid");
verifie("uid invalide refusé", r.statut === 400, r.statut);
r = await appel("/public/joueur?id=palworld&uuid=00000000000000000000000000000000");
verifie("joueur inconnu : 404", r.statut === 404, r.statut);
verifie("fiche sans code ni mot de passe", !JSON.stringify(f).includes(s.palworld.motDePasse) && !JSON.stringify(f).includes(s.code), "");
console.log("taille de la fiche", JSON.stringify(f).length, "octets");

// Paldex de la fiche : combien de chaque espèce, aptitudes au travail, pals d'une espèce (/public/pals).
const jn = (j.joueurs || []).find((x) => x.uid === "AB04E333000000000000000000000000") || {};
verifie("liste : pals possédés par espèce (bases comprises)", jn.possedes && jn.possedes.GhostDragon >= 1 && Object.values(jn.possedes).reduce((a, b) => a + b, 0) > jn.pals, [jn.pals, jn.possedes && Object.values(jn.possedes).reduce((a, b) => a + b, 0)]);
verifie("liste : aptitudes au travail des espèces", j.travaux && /^(\d\d\d)+$/.test(j.travaux.Anubis || ""), j.travaux && j.travaux.Anubis);
verifie("la liste ne porte pas tous les pals", !("palsDe" in j), Object.keys(j));
r = await appel("/public/pals?id=palworld&uuid=AB04E333000000000000000000000000&espece=GhostDragon");
const pe = (r.j && r.j.pals) || [];
verifie("pals d'une espèce : tous des Eidrolon, comptés comme la fiche", r.statut === 200 && pe.length === jn.possedes.GhostDragon && pe.every((p) => p.espece.replace(/^boss_/i, "") === "GhostDragon"), [r.statut, pe.length, jn.possedes.GhostDragon]);
verifie("pals d'une espèce : lieu, passifs, stats", pe.some((p) => p.lieu === "equipe") && pe.every((p) => ["equipe", "box", "base", null].includes(p.lieu) && p.stats && Array.isArray(p.passifs)), pe.map((p) => p.lieu));
const lieux = {};
for (const e of Object.keys(jn.possedes)) { const x = await appel("/public/pals?id=palworld&uuid=AB04E333000000000000000000000000&espece=" + e); for (const p of x.j.pals) lieux[p.lieu] = (lieux[p.lieu] || 0) + 1; }
console.log("lieux des pals de nouss", JSON.stringify(lieux));
r = await appel("/public/pals?id=palworld&uuid=AB04E333000000000000000000000000&espece=../x");
verifie("espèce invalide refusée", r.statut === 400, r.statut);
r = await appel("/public/pals?id=palworld&uuid=00000000000000000000000000000000&espece=GhostDragon");
verifie("pals d'un joueur inconnu : 404", r.statut === 404, r.statut);
// SORTIE_JSON=<fichier> : garde la réponse (données des aperçus de la page).
if (process.env.SORTIE_JSON) (await import("node:fs")).writeFileSync(process.env.SORTIE_JSON, JSON.stringify(j));
console.log("taille de la réponse", JSON.stringify(j).length, "octets");
console.log(ko ? ko + " échec(s)" : "tout est bon (" + ok + ")");
process.exit(ko ? 1 : 0);
