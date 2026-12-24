// Faux Cloudflare pour essai-installation.cs : la connexion (code + PKCE, jeton de renouvellement à usage
// unique), l'API que l'installation guidée appelle, et le vrai Worker survie-gifi, monté avec les
// liaisons et secrets que l'appli a envoyés. Aucun réseau extérieur.
// Une mise à jour y est tenue comme chez Cloudflare : sans keep_bindings les secrets sont perdus, et une
// migration déjà faite est refusée. /releases : fausses versions GitHub (Versions.cs).
// Puis les domaines (Adresses.cs) : l'accord DNS à part, les zones, et un faux deSEC (/desec).
//   POST /essai/regler   { r2, mail, panne, comptes, etranger, clic, muet } : refus à venir (nombre de fois), Worker
//                        dont l'envoi échoue une fois, comptes, Worker d'un autre déjà là, debrancher : débranchements refusés, debranche : plus aucun nom sur un Worker, clic : le
//                        lien du mail de deSEC est cliqué, muet : pas de statistiques du compte
//   POST /essai/publier?nom=…   fichier de la dernière version publiée
//   GET  /essai/etat     scripts (secrets, sha256 des modules), seaux, appels qui écrivent, adresse, crons,
//                        registre, desec (comptes, jetons)
// Usage : node --import wasm-loader.mjs essai-installation.mjs <port> <survie-gifi.js>
import http from "node:http";
import { createHash } from "node:crypto";

const [port, chemin] = process.argv.slice(2);
const mod = await import(chemin);
const sha = (o, forme = "hex") => createHash("sha256").update(o).digest(forme);
const regle = { r2: 0, mail: 0, panne: null, comptes: [{ id: "c1", name: "Kenzo" }] };
const scripts = new Map(), seaux = new Set(), ecritures = [], crons = {}, codes = new Map();
let sousDomaine = null, acces = null, renouvellement = null, serie = 0;
// L'accord DNS du Worker : ses jetons vivent à part de ceux de l'appli.
const dns = { acces: null, renouvellement: null }, zones = [{ id: "a".repeat(32), name: "kenzo-jeux.com" }, { id: "b".repeat(32), name: "exemple.fr" }];
// Noms branchés sur un Worker, et entrées DNS déjà là (comme chez Cloudflare : refus sans « override »).
let branches = [], dejaLa = new Set(["mail.exemple.fr"]);
const desec = { captcha: 0, comptes: {}, sessions: {}, jetons: {} };

const publies = new Map(), objets = new Map(), instances = new Map();
const SEAU = {
  async get(k) { if (!objets.has(k)) return null; const v = objets.get(k); return { body: new Response(v).body, size: v.length, async text() { return String(v); }, async json() { return JSON.parse(v); } }; },
  async head(k) { return objets.has(k) ? { key: k, size: objets.get(k).length } : null; },
  async put(k, v) { objets.set(k, await new Response(v).text()); return { key: k }; },
  async delete(k) { for (const c of [].concat(k)) objets.delete(c); },
  async list({ prefix = "" } = {}) { return { objects: [...objets.keys()].filter((k) => k.startsWith(prefix)).map((key) => ({ key, size: objets.get(key).length, uploaded: new Date() })), truncated: false }; },
};
function envDe(nom) {
  const s = scripts.get(nom), env = {};
  for (const l of s.liaisons) if (l.type === "plain_text") env[l.name] = l.text;
  const ici = "http://127.0.0.1:" + port;
  Object.assign(env, s.secrets, { SEAU, API_CF: ici + "/api", API_OAUTH: ici + "/oauth2/token", API_DESEC: ici + "/desec" });
  env.COORD = { idFromName: (n) => n, get(id) {
    if (!instances.has(id)) { const st = new Map(); instances.set(id, new mod.Coordinateur({ storage: { get: async (k) => st.get(k), put: async (k, v) => { st.set(k, structuredClone(v)); },
      delete: async (k) => st.delete(k), list: async ({ prefix }) => new Map([...st].filter(([k]) => k.startsWith(prefix))) }, blockConcurrencyWhile: (f) => f() }, env)); }
    return { fetch: (r) => instances.get(id).fetch(r) };
  } };
  return env;
}

const refus = (statut, code, message) => ({ statut, corps: { success: false, errors: [{ code, message }], result: null } });
const bon = (result) => ({ statut: 200, corps: { success: true, errors: [], result } });
function jetons() {
  acces = "acces-" + ++serie; renouvellement = "renouvellement-" + serie;
  // 60 s annoncées : l'appli les tient pour finies et renouvelle à chaque appel.
  return { statut: 200, corps: { access_token: acces, refresh_token: renouvellement, expires_in: 60, token_type: "bearer" } };
}

function jetonsDns() {
  dns.acces = "dns-acces-" + ++serie; dns.renouvellement = "dns-renouvellement-" + serie;
  return { statut: 200, corps: { access_token: dns.acces, refresh_token: dns.renouvellement, expires_in: 3600, token_type: "bearer" } };
}

// deSEC : comptes activés par le lien du mail, jetons d'API sans droit d'écriture hors de leurs règles.
function deSEC(req, url, texte) {
  const p = url.pathname.replace(/^\/desec/, ""), m = req.method, d = texte ? JSON.parse(texte) : {}, jeton = (req.headers.authorization || "").replace("Token ", "");
  const rendre = (corps, statut = 200) => ({ statut, corps });
  if (p === "/captcha/") return rendre({ id: "captcha-" + ++desec.captcha, challenge: "iVBORw0KGgo=" }, 201);
  if (p === "/auth/") {
    if (d.captcha.id !== "captcha-" + desec.captcha || d.captcha.solution !== "K7F2Q") return rendre({ captcha: { solution: ["Verification failed."] } }, 400);
    if (d.domain === "pris.dedyn.io") return rendre({ domain: ["This domain name is unavailable."] }, 400);
    desec.comptes[d.email] = desec.comptes[d.email] || { motDePasse: d.password, actif: false, domaines: [d.domain] };
    return rendre({ detail: "Welcome! Please check your mailbox." }, 202);
  }
  if (p === "/auth/login/") {
    const c = desec.comptes[d.email];
    if (!c || !c.actif || c.motDePasse !== d.password) return rendre({ detail: "Invalid username/password." }, 403);
    desec.sessions["session-" + ++serie] = d.email;
    return rendre({ token: "session-" + serie });
  }
  const mail = desec.sessions[jeton], c = desec.comptes[mail], regles = desec.jetons[jeton];
  if (!c && !regles) return rendre({ detail: "Invalid token." }, 401);
  if (p === "/auth/logout/") { delete desec.sessions[jeton]; return rendre({}, 204); }
  if (c && p === "/domains/") {
    if (m === "POST") { c.domaines.push(d.name); return rendre({ name: d.name }, 201); }
    return rendre(c.domaines.map((name) => ({ name, minimum_ttl: 60 })));
  }
  if (c && p === "/auth/tokens/") { desec.jetons["jeton-" + ++serie] = { mail, regles: [] }; return rendre({ id: "id-" + serie, token: "jeton-" + serie }, 201); }
  const [, id] = /^\/auth\/tokens\/id-(\d+)\/policies\/rrsets\/$/.exec(p) || [];
  if (c && id) { desec.jetons["jeton-" + id].regles.push(d); return rendre(d, 201); }
  const [, domaine] = /^\/domains\/([a-z0-9.-]+)\/$/.exec(p) || [];
  if (regles && domaine) return desec.comptes[regles.mail].domaines.includes(domaine) ? rendre({ name: domaine, minimum_ttl: 60 }) : rendre({ detail: "Not found." }, 404);
  return rendre({ detail: "route " + m + " " + p }, 404);
}

async function api(req, url, corps) {
  if (url.pathname.startsWith("/api/zones")) {
    const [, , , id, suite] = url.pathname.split("/"), porteur = (req.headers.authorization || "").slice(7);
    if (porteur !== acces && porteur !== dns.acces) return refus(401, 10000, "Authentication error");
    if (!id && url.searchParams.get("name")) return bon(zones.filter((z) => z.name === url.searchParams.get("name")));
    if (!id) return url.searchParams.get("account.id") === "c2" ? bon(zones) : bon([]);
    if (suite === "dns_records" && porteur !== dns.acces) return refus(403, 10000, "Authentication error");
    return bon(suite ? [] : zones.find((z) => z.id === id));
  }
  if (req.headers.authorization !== "Bearer " + acces) return refus(401, 10000, "Authentication error");
  const p = url.pathname.replace(/^\/api/, ""), m = req.method;
  if (p === "/user") return bon({ email: "kenzo@exemple.fr" });
  if (p === "/accounts") return bon(regle.comptes);
  if (p === "/graphql") {
    if (regle.muet) return { statut: 200, corps: { data: null, errors: [{ message: "not authorized for that account" }] } };
    const v = JSON.parse(corps).variables, n = (requests, actionType) => ({ sum: { requests }, dimensions: { actionType } });
    return { statut: 200, corps: { errors: null, data: { viewer: { accounts: v.c === "c2" && v.mois < v.fin && v.jour.endsWith("T00:00:00Z") ? [{ r2: [n(5, "PutObject"), n(2, "ListObjects"), n(40, "GetObject"), n(3, "HeadObject"), n(9, "DeleteObjects")], appels: [{ sum: { requests: 70 } }, { sum: { requests: 7 } }] }] : [] } } } };
  }
  const suite = p.replace(/^\/accounts\/c2/, "");
  if (suite === p) return refus(403, 9109, "mauvais compte : " + p);
  if (m !== "GET") ecritures.push(m + " " + suite);
  if (suite === "/r2/metrics") return bon({ standard: { published: { payloadSize: 9e9, metadataSize: 1e6, objects: 3 }, uploaded: { payloadSize: 5e8, metadataSize: 0, objects: 1 } }, infrequentAccess: { published: { payloadSize: 0, metadataSize: 0, objects: 0 } } });
  if (suite === "/r2/buckets") {
    if (regle.r2 > 0) { regle.r2--; return refus(403, 10042, "Please enable R2 through the Cloudflare Dashboard."); }
    if (m === "POST") seaux.add(JSON.parse(corps).name);
    return bon({ buckets: [...seaux].map((name) => ({ name })) });
  }
  if (suite === "/workers/subdomain") {
    if (m === "PUT") {
      if (regle.mail > 0) { regle.mail--; return refus(403, 10034, "You need to verify your email address to use Workers."); }
      sousDomaine = JSON.parse(corps).subdomain;
    }
    return sousDomaine ? bon({ subdomain: sousDomaine }) : refus(404, 10007, "workers.api.error.not_found");
  }
  if (suite === "/workers/scripts") return bon([...scripts.keys()].map((id) => ({ id })));
  if (suite === "/workers/domains" && m === "GET") return bon(branches.filter((b) => !url.searchParams.get("hostname") || b.hostname === url.searchParams.get("hostname")));
  if (suite === "/workers/domains" && m === "PUT") {
    const d = JSON.parse(corps);
    if (dejaLa.has(d.hostname) || branches.some((b) => b.hostname === d.hostname && b.service !== d.service)) return refus(409, 100117, "Hostname already has externally managed DNS records");
    branches.push({ id: "d" + ++serie, ...d });
    return bon(branches.at(-1));
  }
  if (suite.startsWith("/workers/domains/") && m === "DELETE") {
    if (regle.debrancher) { regle.debrancher--; return refus(500, 10013, "An unknown error has occurred."); } branches = branches.filter((b) => b.id !== suite.slice(17)); return bon(null); }
  const [, nom, action] = /^\/workers\/scripts\/([a-z-]+)(?:\/([a-z]+))?$/.exec(suite) || [];
  if (!nom) return refus(404, 7003, "route : " + p);
  if (!action && m === "PUT") {
    if (regle.panne === nom) { regle.panne = null; return refus(500, 10013, "An unknown error has occurred."); }
    const f = await new Response(corps, { headers: { "content-type": req.headers["content-type"] } }).formData();
    const meta = JSON.parse(f.get("metadata"));
    if (meta.limits) return refus(400, 100328, "CPU limits are not supported for the Free plan.");
    for (const l of meta.bindings) if ((l.service || l.script_name || nom) !== nom && !scripts.has(l.service || l.script_name)) return refus(400, 10143, "liaison vers un Worker absent : " + l.name);
    if (meta.migrations && scripts.has(nom)) return refus(412, 10079, "Migration tag precondition failed");
    const gardes = (meta.keep_bindings || []).includes("secret_text") ? scripts.get(nom)?.secrets : {};
    const modules = {};
    for (const [k, v] of f) if (k !== "metadata") modules[k] = { sha: sha(Buffer.from(await v.arrayBuffer())), type: v.type };
    if (!modules[meta.main_module]) return refus(400, 10021, "module principal absent");
    scripts.set(nom, { modules, liaisons: meta.bindings.filter((l) => l.type !== "secret_text"), secrets: { ...gardes, ...Object.fromEntries(meta.bindings.filter((l) => l.type === "secret_text").map((l) => [l.name, l.text])) }, classes: meta.migrations?.new_sqlite_classes || scripts.get(nom)?.classes || [] });
    if (instances.size) instances.clear();   // un Worker renvoyé repart
    return bon({});
  }
  if (!scripts.has(nom)) return refus(404, 10007, "This Worker does not exist on your account.");
  const s = scripts.get(nom);
  if (action === "settings") return bon({ bindings: [...s.liaisons, ...Object.keys(s.secrets).map((name) => ({ type: "secret_text", name }))] });
  if (action === "secrets") { const d = JSON.parse(corps); s.secrets[d.name] = d.text; return bon({}); }
  if (action === "subdomain") { s.public = JSON.parse(corps).enabled; return bon({}); }
  if (action === "schedules") { crons[nom] = JSON.parse(corps).map((c) => c.cron); return bon({}); }
  return refus(404, 7003, "route : " + p);
}

http.createServer(async (req, res) => {
  const morceaux = [];
  for await (const m of req) morceaux.push(m);
  const corps = Buffer.concat(morceaux), url = new URL(req.url, "http://local");
  let r;
  if (url.pathname === "/essai/regler") {
    const d = JSON.parse(corps); Object.assign(regle, d);
    if (d.clic) for (const c of Object.values(desec.comptes)) c.actif = true;
    if (d.debranche) branches = [];
    if (d.sansSeau) seaux.clear();
    if (d.etranger) { scripts.clear(); scripts.set(d.etranger, { modules: {}, liaisons: [], secrets: {} }); ecritures.length = 0; }
    r = { statut: 200, corps: {} };
  } else if (url.pathname === "/essai/publier") {
    publies.set(url.searchParams.get("nom"), corps); r = { statut: 200, corps: {} };
  } else if (url.pathname.startsWith("/releases/")) {
    const f = publies.get(url.pathname.replace(/^\/releases\/(latest\/download|download\/v2027\.01\.01-0000)\//, ""));
    res.writeHead(f ? 200 : 404); return res.end(f);
  } else if (url.pathname === "/essai/etat") r = { statut: 200, corps: { scripts: Object.fromEntries(scripts), seaux: [...seaux], ecritures, sousDomaine, crons, renouvellement, dns, branches, desec, registre: objets.get("registre/serveurs.json") } };
  else if (url.pathname === "/oauth2/auth") {
    // La page de Cloudflare, acceptée d'office : rend le code que le navigateur porterait à l'appli.
    const code = "code-" + ++serie; codes.set(code, Object.fromEntries(url.searchParams));
    r = { statut: 200, corps: { code } };
  } else if (url.pathname === "/oauth2/token") {
    const d = Object.fromEntries(new URLSearchParams(corps.toString()));
    const demande = codes.get(d.code);
    if (d.grant_type === "authorization_code" && demande && demande.client_id === d.client_id && demande.redirect_uri === d.redirect_uri && demande.code_challenge_method === "S256"
      && demande.code_challenge === sha(d.code_verifier, "base64url")) { codes.delete(d.code); r = demande.scope.includes("dns.write") ? jetonsDns() : jetons(); }
    else if (d.grant_type === "refresh_token" && d.refresh_token === dns.renouvellement) r = jetonsDns();
    else if (d.grant_type === "refresh_token" && d.refresh_token === renouvellement) r = jetons();
    else r = { statut: 400, corps: { error: "invalid_grant" } };
  } else if (url.pathname.startsWith("/desec/")) r = deSEC(req, url, corps.toString());
  else if (url.pathname.startsWith("/nom/")) {
    // Un nom branché montre le site au 2e essai (certificat) ; « autre… » : un autre site répond à sa place.
    const nom = url.pathname.slice(5), b = branches.find((x) => x.hostname === nom);
    r = nom.startsWith("autre") ? { statut: 200, corps: { bonjour: 1 } } : b && b.vu ? { statut: 200, corps: { serveurs: [] } } : { statut: 525, corps: {} };
    if (b) b.vu = true;
  }
  else if (url.pathname.startsWith("/api/")) r = await api(req, url, corps);
  else {
    const [, nom, sous, reste] = /^\/w\/([a-z-]+)\/([a-z0-9-]+)(\/.*)$/.exec(url.pathname) || [];
    if (nom !== "cloudex" || sous !== sousDomaine || !scripts.get(nom)?.public) { res.writeHead(404); return res.end("There is nothing here yet"); }
    const rep = await mod.default.fetch(new Request("http://local" + reste + url.search, { method: req.method, headers: Object.entries(req.headers).filter(([, v]) => typeof v === "string"), body: corps.length ? corps : undefined }), envDe(nom), { waitUntil() {}, passThroughOnException() {} });
    res.writeHead(rep.status, Object.fromEntries(rep.headers));
    return res.end(Buffer.from(await rep.arrayBuffer()));
  }
  res.writeHead(r.statut, { "content-type": "application/json" });
  res.end(JSON.stringify(r.corps));
}).listen(Number(port), "127.0.0.1", () => console.log("prêt"));
