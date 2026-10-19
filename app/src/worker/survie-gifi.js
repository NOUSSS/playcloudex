// Worker « survie-gifi » : le cerveau des serveurs Minecraft partagés.
//
// - Chaque serveur est un « salon » (« principal » = Survie Lagon, « test »…). Un
//   Durable Object par salon sait qui héberge (verrou avec bail), gère le passage
//   de main et la génération courante du monde. Une génération n'est publiée que
//   par celui qui tient le verrou.
// - R2 garde les fichiers par contenu (<salon>/objets/<sha256>, compressés en
//   gzip par l'appli), les manifestes du monde (<salon>/mondes/<génération>.json),
//   ceux de l'appli (appli/<version>.json, appli/actuelle.json) et le registre des
//   serveurs (registre/serveurs.json : nom, code d'accès, adresses, clé playit).
//
// Accès : l'en-tête X-Code (code d'accès d'un serveur) n'ouvre que ce serveur, plus
// la lecture de l'appli. X-Admin ouvre tout. X-Cle (ancienne clé partagée, avant les
// codes) ouvre encore le salon de l'en-tête X-Salon, le temps que toutes les applis
// se mettent à jour : retirer le secret CLE du Worker la désactive.

const BAIL = 3 * 60 * 1000;        // sans signal de l'hébergeur pendant 3 min : verrou libéré
const RESERVE = 5 * 60 * 1000;     // après un passage de main, la place est gardée 5 min au repreneur
const GARDER_DERNIERES = 30;       // générations du monde gardées quoi qu'il arrive
const GARDER_JOURS = 30;           // + la dernière génération de chacun de ces jours
const GARDER_APPLI = 5;            // versions de l'appli gardées
const REGISTRE = "registre/serveurs.json";
const RESERVES = ["appli", "registre"];   // préfixes R2 qui ne sont pas des serveurs
const ALPHABET = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";   // ni 0/O ni 1/I/L : rien à confondre

function json(donnees, statut = 200) {
  return new Response(JSON.stringify(donnees), {
    status: statut,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" },
  });
}

function nomSalon(req) {
  const s = (req.headers.get("x-salon") || "principal").toLowerCase().replace(/[^a-z0-9-]/g, "");
  return s || "principal";
}

// Vérifie par lots que les objets existent dans R2 ; renvoie ceux qui manquent.
async function manquants(seau, prefixe, hashes) {
  const absents = [];
  for (let i = 0; i < hashes.length; i += 50) {
    const lot = hashes.slice(i, i + 50);
    const tetes = await Promise.all(lot.map((h) => seau.head(prefixe + h)));
    lot.forEach((h, k) => { if (!tetes[k]) absents.push(h); });
  }
  return absents;
}

function hashesDe(manifeste) {
  return new Set(Object.values((manifeste && manifeste.fichiers) || {}).map((f) => f.h));
}

// Un manifeste ne cite que des chemins relatifs qui restent dans le dossier (ni « .. », ni
// chemin absolu) et des sha256 valides : il est appliqué tel quel sur le PC de chacun.
function manifesteValide(fichiers) {
  return Object.entries(fichiers).every(([chemin, f]) =>
    chemin.length > 0 && chemin.length <= 400 && !/[:\\]/.test(chemin) &&
    chemin.split("/").every((s) => s && s !== "." && s !== "..") &&
    f && /^[0-9a-f]{64}$/.test(f.h));
}

// Vérifie qu'un objet envoyé, une fois décompressé, a bien le sha256 qui lui sert de nom.
async function contenuConforme(seau, cle, attendu) {
  const o = await seau.get(cle);
  if (!o) return false;
  try {
    const empreinte = new crypto.DigestStream("SHA-256");
    await o.body.pipeThrough(new DecompressionStream("gzip")).pipeTo(empreinte);
    const hex = [...new Uint8Array(await empreinte.digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
    return hex === attendu;
  } catch (e) {
    return false;
  }
}

async function lireJson(seau, cle) {
  const o = await seau.get(cle);
  return o ? o.json() : null;
}

async function listerTout(seau, prefixe) {
  const tout = [];
  let curseur;
  do {
    const page = await seau.list({ prefix: prefixe, cursor: curseur, limit: 1000 });
    tout.push(...page.objects);
    curseur = page.truncated ? page.cursor : undefined;
  } while (curseur);
  return tout;
}

// ------------------------------------------------------------------ registre des serveurs

// Relu au plus toutes les 30 s par instance du Worker (chaque requête de l'appli en a besoin).
let registreEnCache = null, registreLu = 0;

async function lireRegistre(env, frais) {
  if (frais || !registreEnCache || Date.now() - registreLu > 30000) {
    registreEnCache = (await lireJson(env.SEAU, REGISTRE)) || { serveurs: {} };
    registreLu = Date.now();
  }
  return registreEnCache;
}

async function ecrireRegistre(env, registre) {
  await env.SEAU.put(REGISTRE, JSON.stringify(registre));
  registreEnCache = registre;
  registreLu = Date.now();
}

// Les codes se tapent à la main : casse, espaces et tirets ne comptent pas.
function normaliserCode(code) {
  return String(code || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
}

function serveurDuCode(registre, code) {
  const n = normaliserCode(code);
  if (n.length < 8) return null;
  for (const [id, s] of Object.entries(registre.serveurs))
    if (s.code && normaliserCode(s.code) === n) return id;
  return null;
}

// 12 caractères tirés au hasard (environ 59 bits) : impossible à deviner en essayant.
function nouveauCode() {
  const lettres = [];
  while (lettres.length < 12) {
    for (const o of crypto.getRandomValues(new Uint8Array(16))) {
      if (o < 248 && lettres.length < 12) lettres.push(ALPHABET[o % ALPHABET.length]);
    }
  }
  return [0, 4, 8].map((i) => lettres.slice(i, i + 4).join("")).join("-");
}

// Ce que l'appli reçoit d'un serveur dont elle a le code (la clé playit sert à héberger).
function vueServeur(id, s) {
  return { id, nom: s.nom, adresses: s.adresses || {}, playit: s.playit || null };
}

// Un salon de l'appli ou du registre n'est jamais un serveur, et un nom de serveur reste simple.
function idValide(id) {
  return typeof id === "string" && /^[a-z0-9][a-z0-9-]{1,31}$/.test(id) && !RESERVES.includes(id);
}

async function routesAdmin(req, env, url) {
  const registre = await lireRegistre(env, true);
  if (url.pathname === "/admin/serveurs" && req.method === "GET") return json(registre);
  if (url.pathname === "/admin/serveur" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id)) return json({ erreur: "id" }, 400);
    const avant = registre.serveurs[corps.id] || { cree: Date.now() };
    const s = { ...avant, maj: Date.now() };
    if (typeof corps.nom === "string" && corps.nom.trim()) s.nom = corps.nom.trim().slice(0, 40);
    if (!s.nom) return json({ erreur: "nom" }, 400);
    if (corps.adresses && typeof corps.adresses === "object") s.adresses = corps.adresses;
    if (corps.playit !== undefined) s.playit = corps.playit ? String(corps.playit) : null;
    if (!s.code || corps.nouveauCode) {
      do s.code = nouveauCode(); while (serveurDuCode(registre, s.code));
    }
    registre.serveurs[corps.id] = s;
    await ecrireRegistre(env, registre);
    return json({ ok: true, id: corps.id, ...s });
  }
  // Serveur dont le monde courant manque dans R2 (effacé à la main) : voir « /admin/reparer »
  // dans le Coordinateur. Le Worker ne transmet jamais /admin/… venu d'un joueur.
  if (url.pathname === "/admin/reparer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id) || !registre.serveurs[corps.id]) return json({ erreur: "id" }, 400);
    const stub = env.COORD.get(env.COORD.idFromName(corps.id));
    return stub.fetch(new Request("https://coordinateur/admin/reparer", { method: "POST", headers: { "x-salon": corps.id } }));
  }
  return json({ erreur: "route" }, 404);
}

// ------------------------------------------------------------------ requêtes

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    const admin = !!env.ADMIN && req.headers.get("x-admin") === env.ADMIN;
    const ancienneCle = !!env.CLE && req.headers.get("x-cle") === env.CLE;
    const code = req.headers.get("x-code");
    const demande = nomSalon(req);

    // Qui parle, et à quel salon il a droit.
    let salon, registre = await lireRegistre(env);
    if (code) {
      let id = serveurDuCode(registre, code);
      // Code tout juste créé ou changé par l'admin : le cache de cette instance est peut-être ancien.
      if (!id) id = serveurDuCode((registre = await lireRegistre(env, true)), code);
      if (!id) return json({ erreur: "code" }, 401);
      salon = demande === "appli" ? "appli" : id;
    } else if (admin || ancienneCle) {
      salon = demande;
    } else {
      return json({ erreur: "cle" }, 401);
    }
    if (salon === "registre") return json({ erreur: "salon" }, 400);

    if (url.pathname.startsWith("/admin/")) return admin ? routesAdmin(req, env, url) : json({ erreur: "admin" }, 403);

    // Le serveur de ce code : nom, adresses, clé du tunnel playit.
    if (url.pathname === "/serveur") {
      const s = registre.serveurs[salon];
      return s ? json(vueServeur(salon, s)) : json({ erreur: "absent" }, 404);
    }

    // Une appli d'avant les codes d'accès récupère le code de son salon pour s'en servir ensuite.
    if (url.pathname === "/migration") {
      if (!ancienneCle) return json({ erreur: "cle" }, 401);
      const s = registre.serveurs[salon];
      return s ? json({ ok: true, ...vueServeur(salon, s), code: s.code }) : json({ erreur: "absent" }, 404);
    }

    // Fichiers par contenu : directement entre l'appli et R2.
    const m = url.pathname.match(/^\/objet\/([0-9a-f]{64})$/);
    if (m) {
      const cle = salon + "/objets/" + m[1];
      if (req.method === "GET") {
        const o = await env.SEAU.get(cle);
        if (!o) return json({ erreur: "absent" }, 404);
        return new Response(o.body, { headers: { "content-length": String(o.size), "content-type": "application/gzip" } });
      }
      if (req.method === "PUT") {
        if (salon === "appli" && !admin) return json({ erreur: "admin" }, 403);
        const sha = (req.headers.get("x-sha256-gz") || "").toLowerCase();
        if (!/^[0-9a-f]{64}$/.test(sha)) return json({ erreur: "x-sha256-gz" }, 400);
        // Rangé par son contenu, un objet ne change plus : toutes les générations gardées le partagent.
        if (await env.SEAU.head(cle)) {
          if (req.body) await req.body.pipeTo(new WritableStream());
          return json({ ok: true, deja: true });
        }
        // R2 refuse l'objet si les octets reçus ne correspondent pas au sha256 annoncé.
        try {
          await env.SEAU.put(cle, req.body, { sha256: sha });
        } catch (e) {
          return json({ erreur: "integrite", detail: String(e && e.message || e) }, 422);
        }
        if (!(await contenuConforme(env.SEAU, cle, m[1]))) {
          await env.SEAU.delete(cle);
          return json({ erreur: "contenu" }, 422);
        }
        return json({ ok: true });
      }
      return json({ erreur: "methode" }, 405);
    }

    if (url.pathname === "/appli") {
      if (req.method === "GET") return json((await lireJson(env.SEAU, "appli/actuelle.json")) || { version: 0, fichiers: {} });
      if (req.method === "POST") {
        if (!admin) return json({ erreur: "admin" }, 403);
        const corps = await req.json();
        const fichiers = corps.fichiers || {};
        if (!manifesteValide(fichiers)) return json({ ok: false, erreur: "chemins" }, 400);
        const absents = await manquants(env.SEAU, "appli/objets/", [...hashesDe({ fichiers })]);
        if (absents.length) return json({ ok: false, manquants: absents }, 409);
        const actuelle = await lireJson(env.SEAU, "appli/actuelle.json");
        const version = ((actuelle && actuelle.version) || 0) + 1;
        const manifeste = { version, date: Date.now(), fichiers };
        const texte = JSON.stringify(manifeste);
        await env.SEAU.put("appli/versions/" + version + ".json", texte);
        await env.SEAU.put("appli/actuelle.json", texte);
        return json({ ok: true, version });
      }
      return json({ erreur: "methode" }, 405);
    }

    // Le Durable Object lit le salon dans X-Salon : on y met celui qu'on vient d'autoriser.
    const entetes = new Headers(req.headers);
    entetes.set("x-salon", salon);
    const stub = env.COORD.get(env.COORD.idFromName(salon));
    return stub.fetch(new Request(req, { headers: entetes }));
  },

  // Ménage quotidien : vieilles générations et objets plus référencés.
  async scheduled(evenement, env, ctx) {
    ctx.waitUntil(menage(env));
  },
};

async function menage(env) {
  const seau = env.SEAU;
  const racines = await seau.list({ delimiter: "/" });
  const maintenant = Date.now();
  for (const prefixe of racines.delimitedPrefixes || []) {
    const salon = prefixe.replace(/\/$/, "");
    if (salon === "registre") continue;
    let gardes = [];
    if (salon === "appli") {
      const versions = (await listerTout(seau, "appli/versions/"))
        .map((o) => ({ cle: o.key, n: parseInt(o.key.split("/").pop()) }))
        .filter((v) => v.n > 0).sort((a, b) => b.n - a.n);
      gardes = versions.slice(0, GARDER_APPLI);
      for (const v of versions.slice(GARDER_APPLI)) await seau.delete(v.cle);
      gardes = gardes.map((v) => v.cle).concat("appli/actuelle.json");
    } else {
      const gens = (await listerTout(seau, salon + "/mondes/"))
        .map((o) => ({ cle: o.key, n: parseInt(o.key.split("/").pop()), date: o.uploaded.getTime() }))
        .filter((g) => g.n > 0).sort((a, b) => b.n - a.n);
      const garder = new Set(gens.slice(0, GARDER_DERNIERES).map((g) => g.n));
      const jours = new Set();
      for (const g of gens) {
        if (maintenant - g.date > GARDER_JOURS * 86400000) continue;
        const jour = new Date(g.date).toISOString().slice(0, 10);
        if (!jours.has(jour)) { jours.add(jour); garder.add(g.n); }
      }
      for (const g of gens) if (!garder.has(g.n)) await seau.delete(g.cle);
      gardes = gens.filter((g) => garder.has(g.n)).map((g) => g.cle);
    }

    const references = new Set();
    for (const cle of gardes) for (const h of hashesDe(await lireJson(seau, cle))) references.add(h);
    const aSupprimer = (await listerTout(seau, salon + "/objets/"))
      .filter((o) => !references.has(o.key.split("/").pop()) && maintenant - o.uploaded.getTime() > 86400000)
      .map((o) => o.key);
    for (let i = 0; i < aSupprimer.length; i += 1000) await seau.delete(aSupprimer.slice(i, i + 1000));
  }
}

export class Coordinateur {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
    this.s = null;
  }

  async charger() {
    if (!this.s) {
      this.s = (await this.ctx.storage.get("etat")) ||
        { verrou: null, reserve: null, generation: 0, majMonde: 0, parQui: null };
    }
    const t = Date.now();
    if (this.s.verrou && t - this.s.verrou.signal > BAIL) this.s.verrou = null;
    if (this.s.reserve && t > this.s.reserve.jusqua) this.s.reserve = null;
    return this.s;
  }

  sauver() {
    return this.ctx.storage.put("etat", this.s);
  }

  vue(s) {
    const v = s.verrou;
    return {
      maintenant: Date.now(),
      generation: s.generation,
      majMonde: s.majMonde,
      parQui: s.parQui,
      hebergeur: v ? {
        machine: v.machine, pseudo: v.pseudo, depuis: v.depuis, signal: v.signal,
        etat: v.etat, joueurs: v.joueurs,
        passage: v.passage ? { depuis: v.passage.depuis, candidat: v.passage.candidat } : null,
      } : null,
      reserve: s.reserve,
    };
  }

  async fetch(req) {
    const url = new URL(req.url);
    const salon = nomSalon(req);
    const s = await this.charger();
    const t = Date.now();
    const corps = req.method === "POST" ? await req.json().catch(() => ({})) : {};
    const tient = () => s.verrou && corps.jeton && s.verrou.jeton === corps.jeton;
    const perdu = () => json({ ok: false, perdu: true, ...this.vue(s) }, 409);
    const texte = (v, n) => String(v == null ? "" : v).slice(0, n);

    switch (url.pathname) {
      case "/etat":
        return json(this.vue(s));

      case "/prendre": {
        const machine = texte(corps.machine, 64);
        if (!machine) return json({ erreur: "machine" }, 400);
        // Reprendre son propre verrou (après un plantage) demande le jeton qu'on avait :
        // l'identifiant de machine est visible de tous dans /etat.
        if (s.verrou && (s.verrou.machine !== machine || s.verrou.jeton !== corps.ancien))
          return json({ ok: false, occupe: true, ...this.vue(s) }, 409);
        if (s.reserve && s.reserve.machine !== machine) return json({ ok: false, reserve: true, ...this.vue(s) }, 409);
        s.verrou = {
          machine, pseudo: texte(corps.pseudo, 40) || "?", jeton: crypto.randomUUID(),
          depuis: t, signal: t, etat: "synchro", joueurs: [], passage: null,
        };
        s.reserve = null;
        await this.sauver();
        return json({ ok: true, jeton: s.verrou.jeton, ...this.vue(s) });
      }

      case "/signal": {
        if (!tient()) return perdu();
        s.verrou.signal = t;
        if (typeof corps.etat === "string") s.verrou.etat = texte(corps.etat, 20);
        if (Array.isArray(corps.joueurs)) s.verrou.joueurs = corps.joueurs.slice(0, 100).map((j) => texte(j, 40));
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/passer": {
        if (!tient()) return perdu();
        s.verrou.passage = corps.actif ? { depuis: t, candidat: null } : null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/candidater": {
        const machine = texte(corps.machine, 64);
        if (!s.verrou || !s.verrou.passage) return json({ ok: false, raison: "pas-de-passage", ...this.vue(s) }, 409);
        if (s.verrou.machine === machine) return json({ ok: false, raison: "hebergeur", ...this.vue(s) }, 409);
        const c = s.verrou.passage.candidat;
        if (c && c.machine !== machine) return json({ ok: false, raison: "deja-pris", ...this.vue(s) }, 409);
        s.verrou.passage.candidat = { machine, pseudo: texte(corps.pseudo, 40) || "?", depuis: t };
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/renoncer": {
        const machine = texte(corps.machine, 64);
        const p = s.verrou && s.verrou.passage;
        if (p && p.candidat && p.candidat.machine === machine) p.candidat = null;
        if (s.reserve && s.reserve.machine === machine) s.reserve = null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/liberer": {
        if (!tient()) return perdu();
        const c = s.verrou.passage && s.verrou.passage.candidat;
        s.reserve = corps.passer && c ? { machine: c.machine, pseudo: c.pseudo, jusqua: t + RESERVE } : null;
        s.verrou = null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/monde": {
        if (req.method === "GET") {
          const gen = parseInt(url.searchParams.get("generation") || s.generation);
          if (!gen) return json({ generation: 0, fichiers: {} });
          const m = await lireJson(this.env.SEAU, salon + "/mondes/" + gen + ".json");
          return m ? json(m) : json({ erreur: "absent" }, 404);
        }
        return this.publier(s, salon, corps);
      }

      case "/mondes": {
        const gens = (await listerTout(this.env.SEAU, salon + "/mondes/"))
          .map((o) => ({ generation: parseInt(o.key.split("/").pop()), date: o.uploaded.getTime(), taille: o.size }))
          .filter((g) => g.generation > 0).sort((a, b) => b.generation - a.generation);
        return json({ generations: gens });
      }

      // Admin seulement (via routesAdmin). Revient à la dernière génération dont le manifeste
      // existe encore (0 s'il n'y en a plus) : rien n'est effacé ni écrasé, la prochaine
      // publication prend le numéro suivant, qui n'existe pas.
      case "/admin/reparer": {
        if (s.verrou) return json({ ok: false, occupe: true, ...this.vue(s) }, 409);
        if (!s.generation || await this.env.SEAU.head(salon + "/mondes/" + s.generation + ".json"))
          return json({ ok: true, inchange: true, ...this.vue(s) });
        const gens = (await listerTout(this.env.SEAU, salon + "/mondes/"))
          .map((o) => parseInt(o.key.split("/").pop())).filter((g) => g > 0 && g < s.generation);
        const gen = gens.length ? Math.max(...gens) : 0;
        const m = gen ? await lireJson(this.env.SEAU, salon + "/mondes/" + gen + ".json") : null;
        const avant = s.generation;
        s.generation = gen;
        s.majMonde = m ? m.date : 0;
        s.parQui = m ? m.par : null;
        s.parJeton = null;
        s.reserve = null;
        await this.sauver();
        return json({ ok: true, avant, ...this.vue(s) });
      }
    }
    return json({ erreur: "route" }, 404);
  }

  // Publie une nouvelle génération du monde. Seul le détenteur du verrou peut le
  // faire, et seulement à partir de la génération courante ; tous les fichiers
  // qu'elle cite doivent déjà être dans R2. Une base plus ancienne est acceptée si la
  // génération courante vient du même verrou : sa réponse s'était perdue, et le
  // manifeste envoyé (complet) est de toute façon plus récent.
  async publier(s, salon, corps) {
    let reponse;
    await this.ctx.blockConcurrencyWhile(async () => {
      if (!s.verrou || s.verrou.jeton !== corps.jeton) { reponse = json({ ok: false, perdu: true, ...this.vue(s) }, 409); return; }
      if (corps.base !== s.generation && s.parJeton !== corps.jeton) { reponse = json({ ok: false, conflit: true, ...this.vue(s) }, 409); return; }
      const fichiers = corps.fichiers || {};
      if (!manifesteValide(fichiers)) { reponse = json({ ok: false, erreur: "chemins" }, 400); return; }
      const avant = s.generation ? await lireJson(this.env.SEAU, salon + "/mondes/" + s.generation + ".json") : null;
      const connus = hashesDe(avant);
      const nouveaux = [...hashesDe({ fichiers })].filter((h) => !connus.has(h));
      const absents = await manquants(this.env.SEAU, salon + "/objets/", nouveaux);
      if (absents.length) { reponse = json({ ok: false, manquants: absents }, 409); return; }
      const t = Date.now();
      const gen = s.generation + 1;
      const manifeste = { generation: gen, base: s.generation, date: t, par: s.verrou.pseudo, fichiers };
      await this.env.SEAU.put(salon + "/mondes/" + gen + ".json", JSON.stringify(manifeste));
      s.generation = gen;
      s.majMonde = t;
      s.parQui = s.verrou.pseudo;
      s.parJeton = s.verrou.jeton;
      s.verrou.signal = t;
      await this.sauver();
      reponse = json({ ok: true, ...this.vue(s) });
    });
    return reponse;
  }
}
