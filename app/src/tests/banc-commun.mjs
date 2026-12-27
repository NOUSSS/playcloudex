// Banc de l'adresse MCP commune (worker/commun.js) devant deux vrais cloudex-mcp : celui de la maison, et une installation
// guidée. Tout en mémoire. Usage : node banc-commun.mjs <dépôt>
import { createHash } from "node:crypto";
const [, , depot] = process.argv;
// Un module par Worker, comme en ligne : chacun a ses mémoires.
const cloud = await import(depot + "/app/src/worker/mcp.js?maison"), cloudPote = await import(depot + "/app/src/worker/mcp.js?pote"), commun = await import(depot + "/app/src/worker/commun.js");
let ok = 0, ko = 0;
const verifie = (nom, vrai, vu) => { console.log(vrai ? "OK   " : "ECHEC", nom, vrai ? "" : JSON.stringify(vu).slice(0, 600)); vrai ? ok++ : ko++; };

class Rangement {
  m = new Map();
  async get(k) { if (Array.isArray(k)) return new Map(k.filter((x) => this.m.has(x)).map((x) => [x, structuredClone(this.m.get(x))])); return structuredClone(this.m.get(k)); }
  async put(k, v) { if (typeof k === "object") for (const [a, b] of Object.entries(k)) this.m.set(a, structuredClone(b)); else this.m.set(k, structuredClone(v)); }
  async delete(k) { for (const x of [].concat(k)) this.m.delete(x); }
  async list({ prefix = "", limit = 1e9, startAfter = "" } = {}) { return new Map([...this.m].filter(([k]) => k.startsWith(prefix) && k > startAfter).sort(([a], [b]) => (a < b ? -1 : 1)).slice(0, limit)); }
  async getAlarm() { return 1; }
  async setAlarm() {}
}
const durable = (Classe, env) => { const objets = new Map(); return { idFromName: (n) => n, get: (n) => { if (!objets.has(n)) objets.set(n, new Classe({ storage: new Rangement() }, env)); const o = objets.get(n); return { objet: o, fetch: (u, i) => o.fetch(u instanceof Request ? u : new Request(u, i)) }; } }; };
// Le même registre des deux côtés : mcp-outils.js, qui le garde, est partagé ici.
const REGISTRE = { serveurs: {
  principal: { nom: "Survie Lagon", jeu: "minecraft", code: "ABCD-EFGH-JKLM" }, creatif: { nom: "Créatif", jeu: "minecraft", code: "CREA-0000-1111" }, pal: { nom: "Lagon Palworld", jeu: "palworld", code: "PALW-0000-1111" } } };
const nouveauCloud = (module, poivre, plus) => {
  const env = { POIVRE: poivre, SEAU: { get: async (k) => (k === "registre/serveurs.json" ? { text: async () => JSON.stringify(REGISTRE) } : null), list: async () => ({ objects: [] }) },
    COORD: { idFromName: (n) => n, get: () => ({ fetch: async () => Response.json({ ok: true, ia: true, generation: 0 }) }) }, JEU: { fetch: async () => new Response("", { status: 404 }) }, ...plus };
  env.GARDIEN = durable(module.Gardien, env);
  return env;
};
const maison = nouveauCloud(cloud, "poivre-maison", { COMMUN: "playcloudex.com" }), pote = nouveauCloud(cloudPote, "poivre-pote", { CALCUL_A_PART: "1" });
const env = { POIVRE: "poivre-commun", MAISON: { fetch: (u, i) => cloud.default.fetch(new Request(u, i), maison) } };
env.GARDIEN = durable(commun.Commun, env);
const O = "https://mcp.playcloudex.com", POTE = "https://cloudex-agents.cloudex-7f3k2p.workers.dev";
let poteEnPanne = false;
const passes = [];
globalThis.fetch = async (u, i) => {
  const url = String(u);
  passes.push(url + " " + (i && i.body));
  if (url.startsWith(O + "/")) return commun.default.fetch(new Request(url, i), env);
  if (url.startsWith(POTE + "/") && !poteEnPanne) return cloudPote.default.fetch(new Request(url, i), pote);
  throw new Error("hors du banc : " + url);
};
const poster = async (base, e, W, chemin, corps, entetes = {}) => {
  const r = await W.fetch(new Request(base + chemin, { method: "POST", headers: { "CF-Connecting-IP": "203.0.113.9", "Content-Type": "application/json", ...entetes }, body: typeof corps === "string" ? corps : JSON.stringify(corps) }), e);
  const texte = await r.text(); let j = null; try { j = JSON.parse(texte); } catch {}
  return { statut: r.status, j, texte };
};
const chezMaison = (chemin, corps) => poster("https://cloudex-mcp.banc", maison, cloud.default, chemin, corps);
const chezPote = (chemin, corps) => poster(POTE, pote, cloudPote.default, chemin, corps);
const ici = (chemin, corps, entetes) => poster(O, env, commun.default, chemin, corps, entetes);

const A = (await chezMaison("/compte/creer", { appli: "appli-maison-1", codes: ["ABCD-EFGH-JKLM"] })).j;
const B = (await chezPote("/compte/creer", { appli: "appli-du-pote-1", codes: ["ABCD-EFGH-JKLM", "CREA-0000-1111"] })).j;
verifie("un Worker n'exporte que des fonctions (Cloudflare refuse le reste)", [cloud, commun].every((m) => Object.entries(m).every(([n, x]) => n === "default" || typeof x === "function")), "");
verifie("les deux clouds donnent l'adresse commune", A.mcp === O + "/mcp" && B.mcp === O + "/mcp", [A, B]);

const RETOUR = "https://claude.ai/api/mcp/auth_callback", verificateur = "v".repeat(50), defi = createHash("sha256").update(verificateur).digest("base64url");
const client = (await ici("/oauth/inscription", { client_name: "Claude", redirect_uris: [RETOUR] })).j.client_id;
const demande = { response_type: "code", client_id: client, redirect_uri: RETOUR, code_challenge: defi, code_challenge_method: "S256" };
const FORM = { "Content-Type": "application/x-www-form-urlencoded" };
const ouvrir = (phrase, ip = "203.0.113.9") => ici("/autoriser", new URLSearchParams({ ...demande, phrase }).toString(), { ...FORM, "CF-Connecting-IP": ip });
async function relier(phrase, sans = []) {
  const p = await ouvrir(phrase), proposes = [...p.texte.matchAll(/name="propose" value="([^"]+)"/g)].map((m) => m[1]);
  const f = new URLSearchParams({ ...demande, etape: "serveurs", ticket: (/name="ticket" value="([^"]+)"/.exec(p.texte) || [])[1] || "" });
  for (const id of proposes) { f.append("propose", id); if (!sans.includes(id)) f.append("serveur", id); }
  const fin = await ici("/autoriser", f.toString(), FORM), code = (/[?&;]code=([\w-]+)/.exec(fin.texte) || [])[1];
  const t = await ici("/oauth/jeton", { grant_type: "authorization_code", code, code_verifier: verificateur });
  return { proposes: proposes.sort().join(), acces: t.j && t.j.access_token, page: p };
}
const outil = async (acces, name, args = {}) => { const r = await ici("/mcp", { jsonrpc: "2.0", id: 1, method: "tools/call", params: { name, arguments: args } }, { Authorization: "Bearer " + acces }); return { statut: r.statut, texte: r.j && r.j.result ? r.j.result.content[0].text : r.texte, erreur: r.j && r.j.result && r.j.result.isError }; };

const seul = await relier(B.phrase + "@cloudex-7f3k2p");
verifie("avec la phrase du pote, avant tout lien : ses serveurs à lui seulement", seul.proposes === "creatif@cloudex-7f3k2p,principal@cloudex-7f3k2p" && !!seul.acces, seul);
let r = await ouvrir(B.phrase);
verifie("phrase sans son @ : refusée, et on dit de la copier en entier", r.statut === 400 && /en entier/.test(r.texte), r.texte.slice(-700));
r = await ouvrir(B.phrase + "@evil.exemple.net/x");
verifie("après le @, jamais un autre site", r.statut === 400 && !passes.some((p) => p.includes("evil")), passes.at(-1));

const jetonA = { ...(await chezMaison("/compte/commun", { phrase: A.phrase })).j, racine: true }, jetonB = (await chezPote("/compte/commun", { phrase: B.phrase })).j;
verifie("chaque cloud rend un jeton de ce compte", jetonA.chez === "playcloudex.com" && jetonB.chez === "cloudex-7f3k2p", [jetonA, jetonB]);
r = await ici("/ranger", { appli: "appli-voleur-1", comptes: [jetonA, { ...jetonB, jeton: jetonB.jeton.slice(0, -4) + "0000" }] });
verifie("lier un compte sans son vrai jeton : pas lié", r.j.comptes === 1, r.j);
r = await ici("/ranger", { appli: "appli-maison-1", comptes: [jetonA, jetonB] });
verifie("le PC lie ses deux comptes", r.statut === 200 && r.j.comptes === 2, r.j);

await ici("/ranger", { appli: "appli-voleur-2", comptes: [{ ...jetonB, racine: true }, { chez: "playcloudex.com" }] });
verifie("un autre PC ne reprend pas ce lien", !(await relier(B.phrase + "@cloudex-7f3k2p")).proposes.includes("playcloudex.com"), "");

const tout = await relier(A.phrase);
verifie("une phrase, tous les serveurs des deux clouds", tout.proposes === "creatif@cloudex-7f3k2p,principal@cloudex-7f3k2p,principal@playcloudex.com", tout.proposes);
r = await outil(tout.acces, "serveurs");
verifie("outil serveurs : les trois, chacun avec son cloud", ["principal@playcloudex.com", "principal@cloudex-7f3k2p", "creatif@cloudex-7f3k2p"].every((x) => r.texte.includes(x)), r);
r = await outil(tout.acces, "etat_serveur", { serveur: "Créatif" });
verifie("un nom qui n'est que d'un cloud suffit", !r.erreur && /Créatif/.test(r.texte), r);
r = await outil(tout.acces, "etat_serveur", { serveur: "principal" });
verifie("un identifiant des deux clouds : demande lequel", r.erreur && /Plusieurs/.test(r.texte), r);
r = await outil(tout.acces, "etat_serveur", { serveur: "principal@cloudex-7f3k2p" });
verifie("l'identifiant complet choisit le cloud", !r.erreur && passes.at(-1).startsWith(POTE + "/commun/outil"), [r, passes.at(-1)]);
r = await outil(tout.acces, "etat_serveur", { serveur: "pal" });
verifie("un serveur hors du compte reste fermé", r.erreur && /inconnu/.test(r.texte), r);
const partiel = await relier(A.phrase, ["principal@cloudex-7f3k2p"]);
r = await outil(partiel.acces, "serveurs");
verifie("serveur décoché : pas dans la liste, ni lisible", !r.texte.includes("principal@cloudex-7f3k2p") && r.texte.includes("creatif@") && (await outil(partiel.acces, "etat_serveur", { serveur: "principal@cloudex-7f3k2p" })).erreur, r);

r = (await chezPote("/compte/synchro", { phrase: B.phrase, appli: "appli-du-pote-1", codes: ["ABCD-EFGH-JKLM", "CREA-0000-1111"] })).j;
verifie("la phrase du pote, que son cloud connaît, n'ouvre pas la maison", !(await relier(B.phrase + "@cloudex-7f3k2p")).proposes.includes("playcloudex.com"), "");
verifie("… ni ne montre ses agents", r.agents.length === 2, r.agents);
r = (await chezMaison("/compte/synchro", { phrase: A.phrase, appli: "appli-maison-1", codes: ["ABCD-EFGH-JKLM"] })).j;
verifie("Mon compte montre les agents reliés à l'adresse commune", r.agents.length === 2 && r.agents.every((a) => a.id.startsWith("commun:")), r.agents);
const premier = r.agents[0].id;
r = (await chezMaison("/compte/couper", { phrase: A.phrase, agent: premier })).j;
verifie("Couper d'ici coupe là-bas", r.agents.length === 1, r.agents);

r = await chezPote("/commun/ouvrir", { phrase: B.phrase, reseau: "192.0.2", passe: "inventee" });
verifie("un cloud n'essaie une phrase que pour l'adresse commune", r.statut === 403, r.j);

poteEnPanne = true;
const enPanne = await relier(A.phrase);
r = await outil(enPanne.acces, "serveurs");
verifie("un cloud en panne : les autres se lisent, et c'est dit", /principal@playcloudex/.test(r.texte) && /Pas de réponse/.test(r.texte), r);
await ici("/ranger", { appli: "appli-maison-1", comptes: [jetonA, jetonB] });
await ici("/ranger", { appli: "appli-maison-1", comptes: [jetonA, { chez: "cloudex-7f3k2p" }] });
r = await chezMaison("/compte/synchro", { phrase: A.phrase, appli: "appli-maison-1", codes: ["ABCD-EFGH-JKLM"] });
verifie("… et le compte s'ouvre", r.statut === 200, r.j);
poteEnPanne = false;
verifie("… sans défaire le lien", (await relier(A.phrase)).proposes.includes("creatif@"), "");

const neuve = (await chezPote("/compte/changer", { phrase: B.phrase, graine: "0123456789abcdef".repeat(2), appli: "appli-du-pote-1", codes: ["CREA-0000-1111"] })).j.phrase;
const vieux = Date.now; Date.now = () => vieux() + 31000;
const apres = await relier(A.phrase);
r = await chezPote("/commun/serveurs", { jeton: jetonB.jeton });
verifie("phrase changée : son cloud refuse l'ancien jeton", r.statut === 401, r);
verifie("phrase changée : l'ancien jeton ne lit plus rien", apres.proposes === "principal@playcloudex.com", apres.proposes);
await ouvrir(neuve + "@cloudex-7f3k2p");
verifie("… et l'ancien lien ne revient pas avec la nouvelle", (await relier(A.phrase)).proposes === "principal@playcloudex.com", "");
await ici("/ranger", { appli: "appli-maison-1", comptes: [jetonA, (await chezPote("/compte/commun", { phrase: neuve })).j] });
verifie("… tant que le PC ne l'a pas refait", (await relier(A.phrase)).proposes.includes("creatif@"), "");

await ici("/ranger", { appli: "appli-maison-1", comptes: [jetonA] });
verifie("compte quitté sur le PC : plus lié", (await relier(A.phrase)).proposes === "principal@playcloudex.com", "");

verifie("ni phrase ni code gardés à l'adresse commune", ![A.phrase, B.phrase, neuve, "ABCD-EFGH-JKLM"].some((x) => JSON.stringify([...env.GARDIEN.get("comptes").objet.st.m]).includes(x)), "");
for (let i = 0; i < 20; i++) await ouvrir("lampe lampe lampe lampe", "198.51.100.7");
verifie("20 phrases fausses : ce réseau attend, pas les autres", /Trop d(&#39;|')essais/.test((await ouvrir(A.phrase, "198.51.100.8")).texte) && (await ouvrir(A.phrase)).statut === 200, "");
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
