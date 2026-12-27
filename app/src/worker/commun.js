// Worker « cloudex-commun » (mcp.playcloudex.com) : une seule adresse MCP pour tous les Cloudex. La page demande la phrase
// d'un compte, et l'agent lit ses serveurs dans tous ses clouds, le sien et ceux de ses potes.
//
// Rien des mondes n'est gardé ici : chaque appel est transmis au cloudex-mcp du bon cloud (ses routes /commun/). La phrase
// ne fait que passer ; reste, par compte, un jeton que changer la phrase annule. Les comptes d'une même
// personne sont liés par son PC (POST /ranger, Compte.cs), le seul à les connaître tous : un compte ne se lie qu'avec son jeton.
//
// Un cloud connaît la phrase et le jeton des comptes qu'il porte : seule la phrase d'un compte de son propre cloud (« racine »)
// ouvre aussi les autres. Sinon l'admin du cloud d'un pote lirait ceux de tout le monde.
//
// OAuth, page et protocole : mcp.js. Liaisons (deployer-commun.ps1) : GARDIEN (classe Commun), MAISON (le cloudex-mcp de ce
// compte Cloudflare, sous le nom CHEZ_MAISON), LIMITE, LIMITE_OUTILS, secret POIVRE.
import { entree, Gardien, gardien, json, limite, ipDe, sha256, texteBorne, lirePhrase } from "./mcp.js";
import { ErreurOutil, simplifier, listeOutils, NOMS_JEU } from "./mcp-outils.js";

const CHEZ_MAISON = "playcloudex.com";   // un point : jamais le nom d'une installation
const INSTALLATION = /^[a-z0-9-]{1,63}$/;
const REPONSE_MAX = 8 * 1024 * 1024;   // une image du monde, en base64
const OUBLI = 180 * 86400000;          // ms, PC plus revenu : ses comptes ne sont plus liés
const COMPTES_MAX = 20;                // par personne
const ECHECS_RESEAU = 20;              // phrases fausses d'un réseau en une heure
const NOMS_OUTILS = new Set(listeOutils().map((o) => o.name));

// { statut, j } : j est null si ce cloud n'a pas répondu, ou pas en JSON (Cloudex y est plus ancien, ou n'y est plus).
async function demander(env, chez, action, corps, delai = 10000) {
  const init = { method: "POST", body: JSON.stringify(corps), headers: { "Content-Type": "application/json" }, redirect: "manual", signal: AbortSignal.timeout(delai) };
  try {
    const r = chez === CHEZ_MAISON ? await env.MAISON.fetch("https://maison/commun/" + action, init)
      : await fetch("https://cloudex-agents." + chez + ".workers.dev/commun/" + action, init);
    const j = JSON.parse(await texteBorne(r, REPONSE_MAX));
    return { statut: r.status, j: j && typeof j === "object" ? j : null };
  } catch (e) { console.error("cloud " + action, e && e.message); return { statut: 0, j: null }; }
}

const idDe = (chez, jeton) => {
  const compte = /^([A-Za-z0-9_-]{8,40})\.[0-9a-f]{64}$/.exec(typeof jeton === "string" ? jeton : "");
  return compte && (chez === CHEZ_MAISON || INSTALLATION.test(chez)) ? chez + "/" + compte[1] : null;
};
const chezDe = (id) => id.slice(0, id.indexOf("/"));

// Serveurs d'un compte, nommés « id@cloud » : deux clouds ont souvent un serveur du même identifiant.
const serveursDe = (id, j) => (Array.isArray(j && j.serveurs) ? j.serveurs : []).slice(0, 200)
  .filter((s) => s && typeof s.id === "string" && /^[a-z0-9_-]{1,64}$/i.test(s.id))
  .map((s) => ({ id: s.id + "@" + chezDe(id), nom: String(s.nom || s.id).slice(0, 80), jeu: NOMS_JEU[s.jeu] ? s.jeu : "minecraft" }));

// Tous les serveurs de la personne ; muets : les clouds qui n'ont pas répondu.
async function tousLesServeurs(env, groupe) {
  const serveurs = new Map(), muets = [];
  await Promise.all(groupe.map(async (c) => {
    const { statut, j } = await demander(env, chezDe(c.id), "serveurs", { jeton: c.jeton });
    if (statut === 401 && j && j.erreur === "jeton") await gardien(env, "perdu", c);
    else if (statut !== 200 || !j) muets.push(chezDe(c.id));
    else for (const s of serveursDe(c.id, j)) if (!serveurs.has(s.id)) serveurs.set(s.id, { ...s, compte: c });
  }));
  return { serveurs: [...serveurs.values()], muets };
}

const texteMuets = (muets) => (muets.length ? "\n\nPas de réponse de ce cloud, ses serveurs manquent : " + muets.join(", ") + "." : "");
const enTexte = (texte, isError) => ({ content: [{ type: "text", text: texte }], isError });

async function transmettre(env, compte, nom, args, exclus, agent) {
  const { statut, j } = await demander(env, chezDe(compte.id), "outil", { jeton: compte.jeton, nom, arguments: args, exclus, chez: chezDe(compte.id), agent: agent.qui && agent.qui.nom, construire: true }, 120000);   // construire : lu par les clouds restés à la version d'avant
  if (j && Array.isArray(j.content)) return j;
  if (statut === 401 && j && j.erreur === "jeton") await gardien(env, "perdu", compte);
  return enTexte(statut === 429 ? "Trop de demandes d'un coup : attends une minute avant de continuer."
    : statut === 401 ? "La phrase de ce compte a changé : relie l'agent de nouveau."
    : statut === 404 ? "Le Cloudex de ce serveur est trop ancien pour cette demande."
    : "Le cloud de ce serveur (" + chezDe(compte.id) + ") ne répond pas. Réessaie dans un instant.", true);
}

// Le serveur demandé : identifiant complet, sinon identifiant ou nom, sinon un début de mot s'il n'en désigne qu'un.
function choisir(serveurs, demande) {
  const liste = serveurs.map((s) => s.id + " (" + s.nom + ")").join(", ") || "aucun";
  if (demande == null || demande === "") {
    if (serveurs.length === 1) return serveurs[0];
    throw new ErreurOutil("Précise « serveur » : " + liste + ".");
  }
  const brut = String(demande).trim().toLowerCase(), t = simplifier(demande);
  const complet = serveurs.find((s) => s.id.toLowerCase() === brut);
  if (complet) return complet;
  const court = (s) => s.id.slice(0, s.id.indexOf("@"));
  const exacts = serveurs.filter((s) => court(s).toLowerCase() === brut || simplifier(court(s)) === t || simplifier(s.nom) === t);
  const trouves = exacts.length ? exacts : t ? serveurs.filter((s) => (" " + simplifier(s.nom) + " " + simplifier(court(s))).includes(" " + t)) : [];
  if (trouves.length === 1) return trouves[0];
  throw new ErreurOutil((trouves.length ? "Plusieurs serveurs répondent à « " : "Serveur inconnu de ce compte : « ") + demande + " ». Serveurs : " + liste + ".");
}

const TOUS = {
  async ouvrir(env, texte, reseau, ticket) {
    const p = lirePhrase(texte);
    if (p.erreur) return p;
    const chez = ((/@\s*(\S+)\s*$/.exec(texte) || [])[1] || CHEZ_MAISON).toLowerCase();
    const inconnue = "Cette phrase n'ouvre aucun compte. Copie-la en entier depuis Cloudex, avec la fin après @ s'il y en a une.";
    if (chez !== CHEZ_MAISON && !INSTALLATION.test(chez)) return { erreur: inconnue };
    if ((await gardien(env, "echecs", { reseau })).trop) return { erreur: "trop" };
    const passe = [...crypto.getRandomValues(new Uint8Array(24))].map((x) => x.toString(16).padStart(2, "0")).join("");
    await gardien(env, "passer", { passe: await sha256(passe), chez, reseau });
    const { statut, j } = await demander(env, chez, "ouvrir", { phrase: p.cle, passe });
    if (statut === 429) return { erreur: "trop" };
    if (statut === 404 && j && j.erreur === "inconnue") { await gardien(env, "echecs", { reseau, faux: true }); return { erreur: inconnue }; }
    const id = j && statut === 200 && idDe(chez, j.jeton);
    if (!id) return { erreur: "Le cloud de ce compte ne répond pas, ou son Cloudex n'est pas à jour. Ouvre Cloudex sur le PC de l'admin, puis réessaie." };
    const { groupe } = await gardien(env, "lire", { id, jeton: j.jeton, ticket });
    return { mots: p.mots, serveurs: (await tousLesServeurs(env, groupe)).serveurs };
  },
  async session(env, r) {
    const exclus = new Set(r.agent.exclus || []);
    // Lus une fois par session (30 s).
    let lus = null;
    const lire = async () => {
      if (lus) return lus;
      const l = await tousLesServeurs(env, r.groupe);
      if (!l.muets.length) lus = l;
      return l;
    };
    let connus = [];
    // Dans le cloud de ce compte, tout sauf ces serveurs : un nom y désignerait sinon un serveur décoché.
    const saufEux = (c, eux) => [...connus.map((s) => s.id), ...exclus].filter((x) => x.endsWith("@" + chezDe(c.id)) && !eux.has(x)).map((x) => x.slice(0, x.indexOf("@")));
    const appeler = async (nom, args) => {
      if (!NOMS_OUTILS.has(nom)) return null;
      const a = args && typeof args === "object" && !Array.isArray(args) ? args : {};
      const { serveurs, muets } = await lire(), permis = serveurs.filter((s) => !exclus.has(s.id));
      connus = serveurs;
      if (nom === "serveurs") {
        const parCompte = new Map();
        for (const s of permis) parCompte.set(s.compte, (parCompte.get(s.compte) || new Set()).add(s.id));
        const textes = await Promise.all([...parCompte].map(async ([c, siens]) => {
          const rendu = await transmettre(env, c, nom, {}, saufEux(c, siens), r.agent);
          return rendu.content.map((x) => x.text || "").join("\n");
        }));
        return enTexte((textes.join("\n\n") || "Aucun serveur dans ce compte.") + texteMuets(muets), false);
      }
      try {
        const s = choisir(permis, a.serveur);
        return await transmettre(env, s.compte, nom, { ...a, serveur: s.id.slice(0, s.id.indexOf("@")) }, saufEux(s.compte, new Set([s.id])), r.agent);
      } catch (e) {
        if (e instanceof ErreurOutil) return enTexte(e.message + texteMuets(muets), true);
        throw e;
      }
    };
    return { agent: r.agent, appeler };
  },
};

// ------------------------------------------------------------------ routes de l'appli et des clouds

// POST /ranger { appli, comptes: [{ chez, jeton, racine }] } : tous les comptes de la personne devant ce PC, chacun prouvé par son
// jeton. « appli » est le secret de ce PC (Moi.AppliCommune) : il suffit à garder les liens d'avant. Sans jeton, son cloud n'a pas répondu au PC : ce qui était lié le reste.
async function ranger(env, d) {
  if (typeof d.appli !== "string" || !/^[A-Za-z0-9_-]{8,64}$/.test(d.appli)) return json({ erreur: "Identifiant d'appli manquant." }, 400);
  const donnes = (Array.isArray(d.comptes) ? d.comptes : []).slice(0, COMPTES_MAX).filter((c) => c && typeof c.chez === "string");
  const muets = donnes.filter((c) => !c.jeton).map((c) => ({ chez: c.chez })), surs = [];
  await Promise.all(donnes.map((c) => ({ id: idDe(c.chez, c.jeton), jeton: c.jeton, racine: c.racine === true })).filter((c) => c.id).map(async (c) => {
    const { statut, j } = await demander(env, chezDe(c.id), "serveurs", { jeton: c.jeton });
    if (statut === 200 && j) surs.push(c); else if (statut !== 401) muets.push({ chez: chezDe(c.id), jeton: c.jeton });
  }));
  const { comptes } = await gardien(env, "ranger", { appli: await sha256(d.appli), surs, muets });
  return json({ comptes });
}

export default entree(TOUS, async (chemin, requete, env) => {
  if (!["/ranger", "/agents", "/couper", "/passe"].includes(chemin)) return null;
  let d;
  try { d = JSON.parse(await texteBorne(requete, 65536)); } catch (e) { d = null; }
  if (!d || typeof d !== "object") return json({ erreur: "JSON attendu." }, 400);
  if (chemin === "/ranger") return await limite(env.LIMITE, "ranger:" + ipDe(requete)) ? ranger(env, d) : json({ erreur: "Trop d'appels : réessaie dans une minute." }, 429);
  if (chemin === "/passe") return json(await gardien(env, "passe", { passe: await sha256(String(d.passe || "")), chez: String(d.chez || "") }));
  const id = idDe(d.chez, d.jeton);
  if (!id) return json({ erreur: "Compte illisible." }, 400);
  if (!(await limite(env.LIMITE_OUTILS, "compte:" + id))) return json({ erreur: "Trop d'appels : réessaie dans une minute." }, 429);
  return json(await gardien(env, chemin.slice(1), { id, jeton: d.jeton, agent: String(d.agent || "") }));
});

// ------------------------------------------------------------------ Commun (Durable Object)

// Le Gardien de mcp.js, dont un compte est ici « <cloud>/<compte de ce cloud> » : c:<id> → { id, cree, agents, jeton, pcs }.
// s:<PC> → { comptes: [{ id, jeton, racine }], expire } : les comptes que ce PC a liés. x:<passe> → { chez, reseau, expire }.
export class Commun extends Gardien {
  // Un jeton neuf vient d'une phrase neuve : les agents reliés avec l'ancienne n'entrent plus.
  async poser(id, jeton) {
    const c = await this.st.get("c:" + id) || { id, cree: Date.now(), agents: [], pcs: [], jeton };
    if (c.jeton !== jeton) {
      for (const agent of c.agents || []) await this.st.delete("g:" + agent);
      c.agents = []; c.jeton = jeton;
    }
    await this.st.put("c:" + id, c);
    return c;
  }

  // Ce compte, et ceux qu'il ouvre s'il est chez la personne. Un lien fait avec un ancien jeton ne compte plus.
  async groupeDe(id) {
    const c = await this.st.get("c:" + id), vus = new Map();
    if (!c || !c.jeton) return [];
    vus.set(id, { id, jeton: c.jeton });
    for (const pc of c.pcs || []) {
      const s = await this.st.get("s:" + pc);
      if (!s || !(s.expire > Date.now()) || !s.comptes.some((x) => x.racine && x.id === id && x.jeton === c.jeton)) continue;
      for (const x of s.comptes) {
        const autre = !vus.has(x.id) && vus.size < COMPTES_MAX && await this.st.get("c:" + x.id);
        if (autre && autre.jeton === x.jeton) vus.set(x.id, { id: x.id, jeton: x.jeton });
      }
    }
    return [...vus.values()];
  }

  async agir(action, d) {
    const maintenant = Date.now();
    switch (action) {
      case "lire": {
        await this.poser(d.id, d.jeton);
        await this.st.put("t:" + d.ticket, { compte: d.id, expire: maintenant + 600000 });
        return { groupe: await this.groupeDe(d.id) };
      }
      case "echecs": {
        const cle = (await sha256("reseau:" + d.reseau)).slice(0, 24), dates = await this.echecsDe(cle);
        if (d.faux) await this.st.put("e:" + cle, { dates: [...dates, maintenant].slice(-ECHECS_RESEAU), expire: maintenant + 3600000 });
        return { trop: dates.length >= ECHECS_RESEAU };
      }
      case "passer": await this.st.put("x:" + d.passe, { chez: d.chez, reseau: d.reseau, expire: maintenant + 60000 }); return { ok: true };
      case "passe": {
        const x = await this.st.get("x:" + d.passe);
        if (x) await this.st.delete("x:" + d.passe);
        return x && x.chez === d.chez && x.expire > maintenant ? { reseau: x.reseau } : {};
      }
      case "jeton": {
        const r = await super.agir(action, d);
        if (r.erreur) return r;
        return { ...r, groupe: await this.groupeDe(r.compte.id) };
      }
      case "ranger": {
        const avant = (await this.st.get("s:" + d.appli) || { comptes: [] }).comptes;
        const comptes = d.surs.concat(avant.filter((x) => d.muets.some((m) => m.chez === chezDe(x.id) && (!m.jeton || m.jeton === x.jeton)) && !d.surs.some((y) => y.id === x.id)));
        for (const x of comptes) {
          const c = await this.poser(x.id, x.jeton);
          if (!c.pcs.includes(d.appli)) await this.st.put("c:" + x.id, { ...c, pcs: [...c.pcs, d.appli].slice(-COMPTES_MAX) });
        }
        await this.st.put("s:" + d.appli, { comptes, expire: maintenant + OUBLI });
        return { comptes: comptes.length };
      }
      case "perdu": {
        const c = await this.st.get("c:" + d.id);
        if (c && c.jeton === d.jeton) await this.poser(d.id, null);
        return { ok: true };
      }
      case "agents":
      case "couper": {
        const c = await this.st.get("c:" + d.id);
        if (!c || c.jeton !== d.jeton) return { agents: [] };
        if (action === "couper" && c.agents.includes(d.agent)) await this.supprimerAgent(d.agent);
        return { agents: (await this.vue(await this.st.get("c:" + d.id))).agents };
      }
      default: return super.agir(action, d);
    }
  }

  // En plus du ménage de mcp.js : PC oubliés, et comptes sans agent ni PC.
  async alarm() {
    const maintenant = Date.now(), pcs = new Set();
    for await (const page of this.pages("s:")) for (const [k, s] of page) { if (s.expire > maintenant) pcs.add(k.slice(2)); else await this.st.delete(k); }
    for await (const page of this.pages("x:")) for (const [k, x] of page) if (!(x.expire > maintenant)) await this.st.delete(k);
    await super.alarm();
    for await (const page of this.pages("c:")) for (const [k, c] of page)
      if (!(c.agents || []).length && !(c.pcs || []).some((pc) => pcs.has(pc)) && maintenant - c.cree > 86400000) await this.st.delete(k);
  }
}
