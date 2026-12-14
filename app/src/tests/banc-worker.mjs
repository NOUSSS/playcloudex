if (!crypto.subtle.timingSafeEqual) crypto.subtle.timingSafeEqual = (a, b) => { const x = new Uint8Array(a.buffer ? a.buffer.slice(a.byteOffset, a.byteOffset + a.byteLength) : a), y = new Uint8Array(b.buffer ? b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength) : b); if (x.length !== y.length) throw new TypeError("longueurs"); let d = 0; for (let i = 0; i < x.length; i++) d |= x[i] ^ y[i]; return d === 0; };
// Banc en mémoire pour le Worker survie-gifi : R2 et Durable Objects factices, aucun réseau.
const [, , chemin] = process.argv;
const mod = await import(chemin);
const W = mod.default, Coordinateur = mod.Coordinateur;
const objets = new Map();
const SEAU = {
  async get(k) { if (!objets.has(k)) return null; const v = objets.get(k);
    return { body: v instanceof Uint8Array ? new Response(v).body : v, async text() { return typeof v === "string" ? v : new TextDecoder().decode(v); },
      async json() { return JSON.parse(await this.text()); }, async arrayBuffer() { return v; } }; },
  async head(k) { return objets.has(k) ? { key: k, size: 1 } : null; },
  async put(k, v) { objets.set(k, typeof v === "string" ? v : v); return { key: k }; },
  async delete(k) { objets.delete(k); },
  async list({ prefix = "" } = {}) { return { objects: [...objets.keys()].filter(k => k.startsWith(prefix)).map(key => ({ key })), truncated: false }; },
};
const instances = new Map();
const env = { SEAU, ADMIN: "admin-test" };
env.COORD = {
  idFromName: (n) => n,
  get: (id) => { if (!instances.has(id)) { const st = new Map();
      const ctx = { storage: { get: async k => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); } },
        blockConcurrencyWhile: f => f() };
      instances.set(id, new Coordinateur(ctx, env)); }
    const o = instances.get(id); return { fetch: (r) => o.fetch(r) }; },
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
verifie("code inconnu : 401 code", r.statut === 401 && r.j.erreur === "code", r);
r = await appel("/admin/serveurs", { entetes: { "x-admin": "faux" } });
verifie("fausse clé admin : 401", r.statut === 401, r);
r = await appel("/admin/serveur", { methode: "POST", entetes: { "x-admin": "admin-test" }, corps: { id: "banc", nom: "Banc", nouveau: true } });
verifie("admin crée un serveur", r.statut === 200, r);
r = await appel("/admin/serveurs", { entetes: { "x-admin": "admin-test" } });
const code = r.j && r.j.serveurs && r.j.serveurs.banc && r.j.serveurs.banc.code;
verifie("registre lisible par l'admin", r.statut === 200 && !!r.j.serveurs.banc, r.statut);
if (!code) console.log("(pas de code généré à la création : la suite utilise X-Admin + X-Salon)");
const qui = code ? { "x-code": code } : { "x-admin": "admin-test", "x-salon": "banc" };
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
r = await appel("/signal", { methode: "POST", entetes: qui, corps: { jeton: "faux" } });
verifie("signal avec un faux jeton : perdu", r.statut === 409 && r.j.perdu, r);
r = await appel("/liberer", { methode: "POST", entetes: qui, corps: { jeton } });
verifie("libérer", r.statut === 200, r);
r = await appel("/etat", { entetes: qui });
verifie("/etat : libre de nouveau", r.j && r.j.hebergeur === null, r);
// Générations du monde : une génération sans monde ne remplace jamais une génération qui en a un.
{
  const h = (c) => c.repeat(64);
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
  const { deflateSync, gzipSync } = await import("node:zlib");
  const h = (c) => c.repeat(64);
  // Une région d'un seul morceau, vide (NBT : un compound sans rien) : la tuile est dessinée quand même.
  const region = new Uint8Array(8192 + 4096), dv = new DataView(region.buffer);
  const nbt = deflateSync(new Uint8Array([10, 0, 0, 0]));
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
    && objets.has("banc/tuiles/v1/overworld/" + h("d") + ".png"), r);
  r = await appel("/tuiles/preparer", { methode: "POST", entetes: qui, corps: { chemins: ["world/region/r.0.0.mca"] } });
  verifie("tuiles d'avance : déjà dessinée, rien à refaire", r.statut === 200 && r.j.faites === 0, r);
  const t = await W.fetch(new Request("https://banc/public/tuile?id=banc&dim=overworld&rx=0&rz=0"), env, {});
  const png = new Uint8Array(await t.arrayBuffer());
  verifie("la page reçoit la tuile dessinée d'avance", t.status === 200 && png[1] === 80 && png[2] === 78 && png[3] === 71, t.status);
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
  } finally { Date.now = vraie; }
}
console.log(`\n${ok} réussis, ${ko} en échec`);
process.exit(ko ? 1 : 0);
