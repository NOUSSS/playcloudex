// Essai complet de la vraie appli sur une machine Windows neuve de GitHub (essai-windows.yml), avant de
// publier, avec un vrai compte Cloudflare réservé à cet essai et un vrai serveur Paper :
//   PC 1 : installation guidée, création d'un serveur, hébergement, console et arrêt depuis le site ;
//   PC 2 (un autre dossier) : code du serveur, « Héberger » dans un navigateur jamais connecté, reprise du monde, arrêt,
//   puis « Inviter » une fois Cloudex fermé.
// Tout passe par les pages, comme une personne. Une seule chose est jouée : la connexion à Cloudflare, par un
// faux dash.cloudflare.com (essai-windows.ps1) qui donne le jeton du compte d'essai.
// Pas couvert : la box, les accords de Windows, l'adresse d'un serveur, un joueur qui entre.
//
// Usage : node essai-windows.mjs <dossier de travail>   (préparé par essai-windows.ps1)
//         node essai-windows.mjs nettoyer               (vide le compte d'essai)
// Variables : CLOUDFLARE_ESSAI_JETON ; PFX et PFX_MOT_DE_PASSE (posées par essai-windows.ps1).
import { spawn, execFile, execFileSync } from "node:child_process";
import { createHash, randomBytes } from "node:crypto";
import { createServer } from "node:https";
import { createRequire } from "node:module";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { pathToFileURL } from "node:url";

const JETON = (process.env.CLOUDFLARE_ESSAI_JETON || "").trim();
delete process.env.CLOUDFLARE_ESSAI_JETON;   // ni Cloudex, ni Paper et ses plugins n'en héritent
const API = process.env.API_CLOUDFLARE || "https://api.cloudflare.com/client/v4";   // changée pour essayer ce fichier
const PORT_VUE = 9333;
const LOCALE = "https://appli.survie/";
const SERVEUR = "essai-ci", NOM = "Essai CI";
// Sur les captures : le code du serveur, le mail et le site du compte (fichiers publics avec le dépôt).
const MASQUES = "#creaCode, #creaTexteFin, #encartInstall, #etapesInstall .info, #siteChoix, #champCode, .rejoindre, .po-lien";
// Les Workers d'une installation guidée, dans l'ordre où ils se suppriment (les autres se servent de « cloudex »).
const WORKERS = ["cloudex-web", "cloudex-agents", "cloudex"], SEAU = "cloudex-mondes", TEMOIN = "cloudex-essai-ci";

export const dormir = (ms) => new Promise((r) => setTimeout(r, ms));
const debut = Date.now();
export const dire = (t) => console.log(String(Math.round((Date.now() - debut) / 1000)).padStart(4) + " s  " + taire(t));

// Le journal et les fichiers gardés sont publics avec le dépôt : rien du compte ni du serveur n'y paraît.
const secrets = new Set();
export function cacher(valeur) {
  if (!valeur || secrets.has(valeur)) return;
  secrets.add(valeur);
  if (process.env.GITHUB_ACTIONS) console.log("::add-mask::" + valeur);
}
export const taire = (t) => [...secrets].sort((a, b) => b.length - a.length).reduce((x, s) => x.replaceAll(s, "***"), String(t))
  .replace(/https?:\/\/panel\.warden\.cloud\/claim\/\S+/g, "***");   // Geyser : ce lien donne la main sur l'adresse Bedrock

let quota = null, fini = false;   // erreur posée par surveillerQuota : tout s'arrête là, sauf la fermeture et le ménage
export async function attendre(quoi, secondes, essai) {
  const fin = Date.now() + secondes * 1000;
  let derniere = null;
  while (Date.now() < fin) {
    if (quota && !fini) throw quota;
    try { const r = await essai(); if (r) return r; derniere = null; } catch (e) { if (e.definitif) throw e; derniere = e; }
    await dormir(1000);
  }
  throw new Error("toujours pas après " + secondes + " s : " + quoi + (derniere ? " (" + derniere.message.split("\n")[0] + ")" : ""));
}
const definitif = (message) => Object.assign(new Error(message), { definitif: true });

// ---------- compte Cloudflare d'essai ----------
async function api(methode, chemin, corps) {
  const r = await fetch(API + chemin, { method: methode, headers: { authorization: "Bearer " + JETON, ...(corps ? { "content-type": "application/json" } : {}) },
    body: corps ? JSON.stringify(corps) : undefined, signal: AbortSignal.timeout(60000) });
  const d = await r.json().catch(() => ({}));
  if (!r.ok || d.success === false) throw Object.assign(new Error("Cloudflare, " + methode + " " + chemin.replace(/[0-9a-f]{32}/g, "…") + " : " + r.status + " " + ((d.errors || [])[0] || {}).message), { statut: r.status, codes: (d.errors || []).map((e) => e.code) });
  return d;
}

// Le compte de l'essai, ou une erreur si ce n'en est pas un : l'essai efface Workers et mondes, il ne doit jamais
// tomber sur le compte de quelqu'un. Un compte vide reçoit un seau témoin ; ensuite seul ce témoin autorise à effacer.
export async function compteEssai() {
  if (!JETON) throw new Error("secret CLOUDFLARE_ESSAI_JETON absent (docs/installation-manuelle.md, « Essai complet sous Windows »)");
  cacher(JETON);
  const comptes = (await api("GET", "/accounts?per_page=50")).result;
  if (comptes.length !== 1) throw new Error("le jeton d'essai ouvre " + comptes.length + " comptes : il doit n'en ouvrir qu'un, réservé à l'essai");
  const id = comptes[0].id;
  cacher(id);
  cacher((await api("GET", "/user")).result.email);
  // Le nom workers.dev du compte, s'il en a déjà un : un message d'erreur peut le citer.
  await api("GET", "/accounts/" + id + "/workers/subdomain").then((d) => cacher(d.result.subdomain), () => {});
  let seaux;
  try { seaux = (await api("GET", "/accounts/" + id + "/r2/buckets?per_page=1000")).result.buckets.map((s) => s.name); }
  catch (e) { throw e.codes && e.codes.includes(10042) ? new Error("R2 n'est pas activé sur le compte d'essai : l'activer une fois, à la main, dans son tableau de bord") : e; }
  const workers = (await api("GET", "/accounts/" + id + "/workers/scripts")).result.map((w) => w.id);
  const inconnus = [...workers.filter((w) => !WORKERS.includes(w)), ...seaux.filter((s) => s !== SEAU && s !== TEMOIN)];
  if (inconnus.length) throw new Error("ce compte Cloudflare sert à autre chose (" + inconnus.length + " Workers ou stockages inconnus) : rien n'y a été touché");
  if (!seaux.includes(TEMOIN)) {
    if (workers.length || seaux.length) throw new Error("ce compte Cloudflare a déjà un Cloudex qui ne vient pas de l'essai : rien n'y a été touché");
    await api("POST", "/accounts/" + id + "/r2/buckets", { name: TEMOIN });
  }
  return { id, workers, seaux };
}

export async function nettoyer() {
  const { id, workers, seaux } = await compteEssai();
  for (const w of WORKERS.filter((n) => workers.includes(n))) await api("DELETE", "/accounts/" + id + "/workers/scripts/" + w + "?force=true");
  let objets = 0;
  if (seaux.includes(SEAU)) {
    const seau = "/accounts/" + id + "/r2/buckets/" + SEAU;
    for (;;) {   // toujours la première page : elle se vide à mesure
      const cles = (await api("GET", seau + "/objects?per_page=1000")).result.map((o) => o.key);
      if (!cles.length) break;
      await api("DELETE", seau + "/objects", cles);
      objets += cles.length;
    }
    await api("DELETE", seau);
  }
  dire("Compte d'essai vidé (" + objets + " fichiers).");
  return id;
}

// ---------- quota gratuit ----------
// Le compte d'essai a une carte, demandée par R2 : il ne doit jamais rien coûter. L'offre gratuite, et la
// part au-delà de laquelle l'essai ne part pas ou s'arrête. La marge couvre le retard des compteurs de
// Cloudflare.
const GRATUIT = { octets: 10e9, ecritures: 1e6, lectures: 10e6, appels: 1e5 };   // Go et opérations R2 par mois, appels des Workers par jour
const NOMS = { octets: "stockage", ecritures: "écritures R2 du mois", lectures: "lectures R2 du mois", appels: "appels des Workers du jour" };
const PART_DEPART = 0.4, PART_ARRET = 0.6;
const LECTURES = ["HeadBucket", "HeadObject", "GetObject", "UsageSummary", "GetBucketEncryption", "GetBucketLocation", "GetBucketCors", "GetBucketLifecycleConfiguration"];
const GRATUITES = ["DeleteObject", "DeleteObjects", "DeleteBucket", "AbortMultipartUpload"];
const REQUETE = "query($c:String!,$mois:Time!,$jour:Time!){viewer{accounts(filter:{accountTag:$c}){"
  + "r2:r2OperationsAdaptiveGroups(limit:1000,filter:{datetime_geq:$mois}){sum{requests} dimensions{actionType}}"
  + " appels:workersInvocationsAdaptive(limit:1000,filter:{datetime_geq:$jour}){sum{requests}}}}}";

export async function consomme(id) {
  const jour = new Date().toISOString().slice(0, 10) + "T00:00:00Z", mois = jour.slice(0, 8) + "01T00:00:00Z";
  const g = await api("POST", "/graphql", { query: REQUETE, variables: { c: id, mois, jour } });
  const compte = g.data && g.data.viewer.accounts[0];
  if (!compte) throw new Error("consommation du compte d'essai illisible (droit « Account Analytics : Read » du jeton ?) : " + (((g.errors || [])[0] || {}).message || ""));
  const metriques = (await api("GET", "/accounts/" + id + "/r2/metrics")).result, u = { octets: 0, ecritures: 0, lectures: 0, appels: 0 };
  for (const classe of Object.values(metriques)) for (const e of Object.values(classe)) u.octets += (e.payloadSize || 0) + (e.metadataSize || 0);
  // Une opération inconnue compte comme une écriture, la plus chère.
  for (const { sum, dimensions } of compte.r2) if (!GRATUITES.includes(dimensions.actionType)) u[LECTURES.includes(dimensions.actionType) ? "lectures" : "ecritures"] += sum.requests;
  for (const { sum } of compte.appels) u.appels += sum.requests;
  return u;
}
const pourCent = (n) => (100 * n).toLocaleString("fr-FR", { maximumFractionDigits: 1 }) + " %";
export const direConsomme = (u) => Object.keys(GRATUIT).map((k) => NOMS[k] + " " + pourCent(u[k] / GRATUIT[k])).join(", ");
export function verifierQuota(u, part) {
  const trop = Object.keys(GRATUIT).filter((k) => !(u[k] <= part * GRATUIT[k]));
  if (trop.length) throw definitif("quota gratuit du compte d'essai trop entamé, l'essai s'arrête avant de coûter (" + direConsomme(u) + ")");
}
// Pendant l'essai, chaque minute. Deux lectures ratées de suite arrêtent aussi : on n'avance pas sans compteur.
function surveillerQuota(id) {
  let ratees = 0;
  return setInterval(async () => {
    try { verifierQuota(await consomme(id), PART_ARRET); ratees = 0; }
    catch (e) { if (e.definitif || ++ratees > 1) quota = quota || Object.assign(e, { definitif: true }); }
  }, 60000);
}
// Ménage raté : le stockage se vide quand même tout seul au bout d'un jour.
const effacerSeul = (id) => api("PUT", "/accounts/" + id + "/r2/buckets/" + SEAU + "/lifecycle", { rules: [{ id: "essai", enabled: true, conditions: { prefix: "" },
  deleteObjectsTransition: { condition: { type: "Age", maxAge: 86400 } } }] });

// ---------- la page de connexion de Cloudflare, jouée ----------
// Mêmes contrôles que Cloudflare : client, forme de la demande, PKCE. Rend le nombre de connexions faites.
export function fausseConnexion(options, port = 443) {
  const demandes = new Map(), faites = { n: 0 };
  const serveur = createServer(options, async (req, res) => {
    const url = new URL(req.url, "https://dash.cloudflare.com");
    const json = (statut, d) => { res.writeHead(statut, { "content-type": "application/json" }); res.end(JSON.stringify(d)); };
    if (req.method === "GET" && url.pathname === "/oauth2/auth") {
      const p = url.searchParams, retour = p.get("redirect_uri") || "";
      if (p.get("response_type") !== "code" || !/^[0-9a-f]{32}$/.test(p.get("client_id") || "") || p.get("code_challenge_method") !== "S256" || !p.get("code_challenge")
        || !p.get("state") || !/^http:\/\/127\.0\.0\.1:\d+\/retour$/.test(retour)) return json(400, { error: "invalid_request" });
      const code = randomBytes(24).toString("base64url");
      demandes.set(code, { defi: p.get("code_challenge"), retour, client: p.get("client_id") });
      res.writeHead(302, { location: retour + "?code=" + code + "&state=" + encodeURIComponent(p.get("state")) });
      return res.end();
    }
    if (req.method === "POST" && url.pathname === "/oauth2/token") {
      let corps = "";
      for await (const m of req) corps += m;
      const p = new URLSearchParams(corps), d = demandes.get(p.get("code"));
      demandes.delete(p.get("code"));   // un code ne sert qu'une fois
      const bon = p.get("grant_type") === "refresh_token" ? p.get("refresh_token") === "essai"
        : d && d.client === p.get("client_id") && d.retour === p.get("redirect_uri") && createHash("sha256").update(p.get("code_verifier") || "").digest("base64url") === d.defi;
      if (!bon) return json(400, { error: "invalid_grant" });
      faites.n++;
      return json(200, { access_token: JETON, refresh_token: "essai", expires_in: 3600, token_type: "bearer" });
    }
    json(404, {});
  });
  return new Promise((ok, ko) => { serveur.once("error", ko); serveur.listen(port, "127.0.0.1", () => ok({ serveur, faites })); });
}

// ---------- un « PC » : une copie de Cloudex dans son dossier ----------
let chromium;
try { chromium = createRequire(import.meta.url)("playwright").chromium; } catch { }   // « nettoyer » s'en passe

export class PC {
  constructor(nom, dossier, captures) { this.nom = nom; this.dossier = dossier; this.captures = captures; this.lu = 0; }
  lire(relatif) { const f = join(this.dossier, relatif); return existsSync(f) ? readFileSync(f, "utf8") : ""; }
  journal() { return this.lire("app/journal-appli.txt"); }
  console() { return this.lire("serveurs/" + SERVEUR + "/logs/latest.log"); }

  lancer(...options) {
    dire(this.nom + " : ouverture de Cloudex");
    spawn(join(this.dossier, "Cloudex.exe"), ["--port-vue=" + PORT_VUE, ...options], { cwd: this.dossier, detached: true, stdio: "ignore" }).unref();
    return this.suivre();
  }

  // La vue de l'appli lancée : son interface locale, d'où partent l'installation et l'ajout d'un code.
  async suivre() {
    this.page = await attendre("l'interface de Cloudex", 90, async () => {
      if (this.navigateur) await this.navigateur.close().catch(() => {});
      this.navigateur = await chromium.connectOverCDP("http://127.0.0.1:" + PORT_VUE);
      return this.navigateur.contexts().flatMap((c) => c.pages()).find((p) => p.url().startsWith(LOCALE));
    });
    this.page.setDefaultTimeout(30000);
    await attendre("le premier état de l'appli", 60, () => this.page.evaluate("typeof etat.etat === 'string'"));
  }

  // Ce que dit la page du serveur de ce PC ; null tant qu'elle ne le joint pas.
  etat() { return this.page.evaluate("(() => { const c = window.Cloudex && window.Cloudex.ctx(); return c && c.pc && c.pc.ouvert && c.etat ? c.etat.etat : null; })()"); }

  // La page du serveur, reliée à ce PC : dans la fenêtre de Cloudex (elle y passe d'elle-même après la création du
  // premier serveur, une fois au calme) ou dans l'onglet que Cloudex a ouvert.
  async attendrePageServeur(secondes) {
    await attendre("la page du serveur reliée à ce PC", secondes, async () => {
      if (this.page.url().startsWith(LOCALE)) { if (await this.page.locator("#modalChamp").isVisible()) await this.donnerPseudo(); return false; }
      return (await this.etat()) !== null;
    });
  }

  async capturer(nom) {
    const p = this.page;
    await p.screenshot({ path: join(this.captures, this.nom.replace(" ", "") + "-" + nom + ".png"), mask: [p.locator(MASQUES)], timeout: 15000 })
      .catch((e) => dire("capture « " + nom + " » ratée : " + e.message.split("\n")[0]));
  }

  // « Héberger » ou « Arrêter », dans la barre de la page du serveur.
  // Un bouton qui vient de changer ignore les clics un court instant : on reclique tant que rien ne bouge.
  async cliquer(texte, parti) {
    await attendre("le clic sur « " + texte + " »", 60, async () => {
      if (await parti()) return true;
      if (await this.demandePseudo().isVisible()) await this.donnerPseudo();
      else await this.page.locator("#apPoste").getByRole("button", { name: texte, exact: true }).click({ timeout: 5000 });
      await dormir(2500);
      return parti();
    });
  }

  // PC sans Minecraft : Cloudex ne connaît pas le pseudo, et le demande avant d'héberger, dans son interface ou sur le site.
  demandePseudo() { return this.page.locator("#modalChamp, dialog.pl-fen input[aria-label^='Ton pseudo']"); }
  async donnerPseudo() {
    await this.demandePseudo().fill("Essai_" + this.nom.replace(" ", ""));
    await this.page.getByRole("button", { name: /^(Valider|Enregistrer)$/ }).click();
  }

  async heberger() {
    await this.cliquer("Héberger", async () => !["arrete", null].includes(await this.etat()));
    await this.attendreEnLigne();
  }

  // Le serveur part sans clic, une fois le pseudo donné s'il est demandé.
  async demarrerSeul() {
    await attendre("le démarrage tout seul du serveur", 60, async () => {
      if (await this.demandePseudo().isVisible()) await this.donnerPseudo();
      return !["arrete", null].includes(await this.etat());
    });
    await this.attendreEnLigne();
  }

  async attendreEnLigne() {
    let parti = false;
    await attendre("le serveur en ligne", 900, async () => {
      const e = await this.etat();
      if (e === "arrete" && parti) throw definitif("le démarrage s'est arrêté : " + this.journal().trim().split("\n").pop());
      if (e && e !== "arrete") parti = true;
      return e === "enligne";
    });
    dire(this.nom + " : serveur en ligne");
    await this.capturer("en-ligne");
  }

  // Une commande dans la console du site, répétée jusqu'à sa réponse dans le journal de Paper.
  async commander(commande, reponse) {
    await attendre("la réponse à « " + commande + " »", 90, async () => {
      const avant = this.console().length, champ = this.page.locator(".ap-cmd input");
      if (!(await champ.isVisible())) await this.page.locator(".pl-pages").getByRole("button", { name: "Console" }).click();
      await champ.fill(commande);
      await champ.press("Enter");
      for (let i = 0; i < 10; i++) { await dormir(500); if (reponse.test(this.console().slice(avant))) return true; }
      return false;
    });
  }

  async arreter() {
    const avant = this.journal().length;
    await this.cliquer("Arrêter", async () => !["enligne", null].includes(await this.etat()));
    await attendre("le serveur arrêté et son monde envoyé", 900, async () => {
      const j = this.journal().slice(avant);
      if (/Envoi du monde raté \(essai 3\/3\)/.test(j)) throw definitif("l'envoi du monde a raté trois fois (journal de l'appli)");
      return (await this.etat()) === "arrete" && /Monde envoyé au cloud \(génération \d+\)/.test(j);
    });
    dire(this.nom + " : arrêté, monde envoyé");
    await this.capturer("arrete");
  }

  async fermer() {
    if (this.navigateur) await this.navigateur.close().catch(() => {});
    this.navigateur = null;
    try { execFileSync("taskkill", ["/IM", "Cloudex.exe"], { stdio: "ignore" }); } catch { if (!ouverte()) return; }   // refusé aussi quand il n'a pas de fenêtre
    // Lancé par un lien, il n'a pas de fenêtre à fermer : rien ne tourne plus, il s'en irait seul au bout de 10 min.
    if (this.sansFenetre) { await dormir(5000); try { execFileSync("taskkill", ["/F", "/T", "/IM", "Cloudex.exe"], { stdio: "ignore" }); } catch {} }
    await attendre("la fermeture de Cloudex", 60, () => !ouverte());
    // Sa vue finit après lui, et tient encore le port du « PC » suivant.
    await attendre("la fermeture de sa vue", 60, () => fetch("http://127.0.0.1:" + PORT_VUE + "/json/version").then(() => false, () => true));
  }
}
const ouverte = () => /Cloudex\.exe/i.test(execFileSync("tasklist", ["/FI", "IMAGENAME eq Cloudex.exe", "/NH"], { encoding: "utf8" }));

// ---------- le parcours ----------
export async function installer(pc) {
  const p = pc.page;
  await p.locator("#btnCreerMes").click();
  await p.locator("#btnConnecter").click();
  await attendre("la fin de l'installation", 600, async () => {
    if (await p.locator("#choixDomaines, #btnPret").filter({ visible: true }).count()) return true;
    if (await p.locator("#encartInstall").isVisible()) throw definitif("l'installation s'arrête : " + await p.locator("#encartInstall").innerText());
    return false;
  });
  await pc.capturer("installe");
}

export async function creer(pc) {
  const p = pc.page;
  await p.evaluate("ouvrirCreation()");   // le site la fait d'habitude, mais il exige un domaine
  await p.locator("#creaNom").fill(NOM);
  await p.locator("#creaId").fill(SERVEUR);
  await p.locator("#creaJoignable").uncheck();   // la box et l'adresse ne s'essaient pas ici
  await pc.capturer("creation");
  await attendre("un formulaire complet", 60, () => p.locator("#creaValider").isEnabled());
  await p.locator("#creaValider").click();
  await attendre("la création du serveur", 900, async () => {
    if (await p.locator("#creaFin").isVisible()) return true;
    if (await p.locator("#creaTexte.err").isVisible()) throw definitif(await p.locator("#creaTexte").innerText());
    return false;
  });
  const lien = (await p.locator("#creaCode code").innerText()).trim(), code = lien.split("#invite/").pop();
  cacher(code); cacher(code.split("@")[0]);
  await pc.capturer("cree");
  await p.locator("#creaBoutons").getByRole("button", { name: "Fermer", exact: true }).click();
  return code;
}

export async function rejoindre(pc, code) {
  const p = pc.page;
  await p.locator("#btnRejoindreDes").click();
  await p.locator("#btnColler").click();
  await p.locator("#champCode").fill(code);
  await p.locator("#btnRejoindre").click();
  // La fenêtre passe au site au bout de 3 s, selon ce qu'il répond à /api/fenetre : l'un ou l'autre convient.
  await attendre("le serveur ajouté par son code", 60, async () => {
    if (!p.url().startsWith(LOCALE)) return new URL(p.url()).pathname === "/" + SERVEUR;
    const aide = p.locator("#aideCode.err");
    if (await aide.isVisible()) throw definitif("code refusé : " + await aide.innerText());
    return p.evaluate("etat.serveur && etat.serveur.id === '" + SERVEUR + "'");
  });
}

// Un geste sur la page publique, dans un navigateur pas connecté, avec le lien d'invitation d'un pote. Rend l'onglet
// connecté que Cloudex ouvre alors.
async function ongletConnecte(edge, adresse, code, geste) {
  await edge.clearCookies();
  const visite = await edge.newPage();
  await visite.goto(adresse + "#invite/" + code.split("@")[0]);
  await visite.locator("html.pl-visiteur").waitFor();   // la page sait qu'elle n'est pas connectée : ses boutons répondent
  const avant = edge.pages();
  await geste(visite);
  return attendre("l'onglet connecté ouvert par Cloudex", 120, async () => {
    for (const p of edge.pages()) if (!avant.includes(p) && p.url().split("#")[0] === adresse && await p.locator("html.pl").count()) return p;
  });
}

// « Héberger » : dans l'onglet rendu, le serveur démarre tout seul.
export const hebergerDuSite = (edge, adresse, code, captures) => ongletConnecte(edge, adresse, code, async (visite) => {
  await visite.screenshot({ path: join(captures, "site.png"), mask: [visite.locator(MASQUES)] });
  await visite.locator("#hebergerHaut").click();
  await visite.getByRole("button", { name: "Ouvrir Cloudex", exact: true }).click();
});

// « Se connecter » ouvre Cloudex tout seul.
export const connecter = (edge, adresse, code) => ongletConnecte(edge, adresse, code, async (visite) => {
  await visite.getByRole("button", { name: "Se connecter", exact: true }).click();
});

// « Inviter » dans un onglet connecté, resté sur une autre page du serveur : le lien affiché.
export async function lienInviter(page) {
  await page.locator(".pl-pages").getByRole("button", { name: "Serveur", exact: true }).click();
  await page.locator("#poInviter").click();
  return (await page.locator("dialog[open] .po-lien code").innerText()).trim();
}

// Premier hébergement du serveur d'un pote : Cloudex demande un oui sur ce PC (ExigerConfiance). WM_COMMAND, IDYES.
const direOui = () => new Promise((fini, rate) => execFile("powershell", ["-NoProfile", "-Command", `
  Add-Type -Namespace Essai -Name Fenetres -MemberDefinition '[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string classe, string titre);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr f, uint m, IntPtr w, IntPtr l);'
  foreach ($i in 1..720) {
    $f = [Essai.Fenetres]::FindWindow('#32770', 'Cloudex')
    if ($f -ne [IntPtr]::Zero) { [void][Essai.Fenetres]::PostMessage($f, 0x111, [IntPtr]6, [IntPtr]::Zero); exit 0 }
    Start-Sleep -Milliseconds 250
  }
  exit 1`], (e) => (e ? rate(new Error("Cloudex n'a pas demandé s'il faut faire confiance au serveur")) : fini())));

// Cloudex lancé, mais sa vue ne répond pas : ce que montre l'écran, et ce qui tourne.
function sansVue(captures) {
  const image = join(captures, "ecran-echec.png").replaceAll("'", "''");
  try {
    dire("Processus :\n" + execFileSync("powershell", ["-NoProfile", "-Command", `
      [Console]::OutputEncoding = [Text.Encoding]::UTF8
      Get-CimInstance Win32_Process -Filter "Name='Cloudex.exe' or Name='msedgewebview2.exe'" | ForEach-Object { "$($_.ProcessId) $($_.CommandLine)" }
      Add-Type -AssemblyName System.Windows.Forms, System.Drawing
      $e = [Windows.Forms.Screen]::PrimaryScreen.Bounds
      $i = New-Object Drawing.Bitmap $e.Width, $e.Height
      [Drawing.Graphics]::FromImage($i).CopyFromScreen($e.Location, [Drawing.Point]::Empty, $e.Size)
      $i.Save('${image}')`], { encoding: "utf8", timeout: 30000 }));
  } catch (e) { dire("écran pas capturé : " + e.message.split("\n")[0]); }
}

async function parcours(travail) {
  const captures = join(travail, "captures");
  mkdirSync(captures, { recursive: true });
  const pc1 = new PC("PC 1", join(travail, "pc1", "Cloudex"), captures), pc2 = new PC("PC 2", join(travail, "pc2", "Cloudex"), captures);
  const marque = randomBytes(8).toString("hex");
  let connexion, edge, compte, garde, enCours = pc1, erreur = null;
  try {
    compte = await nettoyer();   // restes d'un essai coupé
    const avantEssai = await attendre("la consommation du compte d'essai", 30, () => consomme(compte));
    dire("Quota gratuit déjà consommé : " + direConsomme(avantEssai));
    verifierQuota(avantEssai, PART_DEPART);
    garde = surveillerQuota(compte);
    connexion = await fausseConnexion({ pfx: readFileSync(process.env.PFX), passphrase: process.env.PFX_MOT_DE_PASSE });

    // Les pages que Cloudex ouvre arrivent dans cet Edge (essai-windows.ps1) : il est là avant lui.
    edge = await chromium.launchPersistentContext(join(travail, "edge"), { channel: "msedge", headless: false, viewport: null, args: ["--do-not-de-elevate"] });

    // Sans joueur, l'appli n'envoie rien avant l'arrêt : cette option lui fait envoyer le monde quand même.
    await pc1.lancer("--test-envoi=20");
    await pc1.capturer("accueil");
    await installer(pc1);
    if (!connexion.faites.n) throw new Error("l'installation a fini sans passer par la connexion");
    dire("PC 1 : installation guidée finie");
    await effacerSeul(compte);
    const installation = (pc1.lire("app/connexion.txt").match(/\/\/cloudex\.([a-z0-9-]+)\.workers\.dev/) || [])[1];
    if (!installation) throw new Error("l'installation n'a pas noté l'adresse de son cloud");
    cacher(installation);
    const code = await creer(pc1);
    dire("PC 1 : serveur créé");
    if (code.split("@")[1] !== installation) throw new Error("le code du serveur ne dit pas dans quel cloud aller");
    // Le serveur démarre tout seul après sa création ; la fenêtre passe au site une fois qu'il a fini.
    // Site qui ne remplace plus la fenêtre (FENETRE à false, retour en arrière) : le PC 1 se pilote d'un onglet.
    const adresse = "https://cloudex-web." + installation + ".workers.dev/" + SERVEUR;
    const f = await attendre("la réponse du site", 60, async () => (await fetch(new URL("/api/fenetre", adresse))).json());
    if (!f.fenetre && !f.admin) {
      if (await pc1.demandePseudo().isVisible()) await pc1.donnerPseudo();
      pc1.page = await connecter(edge, adresse, code);
    }
    await pc1.attendrePageServeur(900);
    dire("PC 1 : la page du serveur est reliée, " + (f.fenetre || f.admin ? "dans sa fenêtre" : "dans un onglet"));
    if ((await pc1.etat()) === "arrete") await pc1.heberger(); else await pc1.attendreEnLigne();
    // Deux traces dans le monde : une donnée et un bloc (les régions, l'essentiel d'un envoi).
    await pc1.commander('data modify storage cloudex:essai marque set value "' + marque + '"', /Modified storage cloudex:essai|Nothing changed/);
    await pc1.commander("forceload add 0 0", /force load|force loaded/i);
    await pc1.commander("setblock 0 300 0 minecraft:diamond_block", /Changed the block|Could not set the block/);
    // PC 2 relira le monde par la console, qui ne va pas sans « joueurs », puis invitera.
    await pc1.page.evaluate("window.Cloudex.ctx().ordre('droitsChanger', { qui: 'tous', droits: { joueurs: true, console: true, inviter: true } }, 30000)");
    const avant = pc1.journal().length;
    await attendre("un envoi du monde pendant la partie", 600, () => /Monde envoyé au cloud \(\d+ fichier/.test(pc1.journal().slice(avant)));
    dire("PC 1 : monde envoyé pendant la partie");
    await pc1.arreter();
    await pc1.fermer();

    enCours = pc2;
    await pc2.lancer();
    await rejoindre(pc2, code);
    dire("PC 2 : serveur ajouté par son code");
    await pc2.fermer();   // le bouton du site doit rouvrir Cloudex lui-même

    pc2.sansFenetre = true;
    const oui = direOui();
    oui.catch(() => {});   // relu plus bas
    pc2.page = await hebergerDuSite(edge, adresse, code, captures);
    dire("PC 2 : Cloudex ouvert par le site, onglet connecté");
    await pc2.attendrePageServeur(60);
    await oui;
    dire("PC 2 : oui donné à la question de Cloudex");
    await pc2.demarrerSeul();   // « Héberger » a déjà été cliqué, avant la connexion
    await pc2.commander("data get storage cloudex:essai marque", new RegExp(marque));
    await pc2.commander("execute if block 0 300 0 minecraft:diamond_block", /Test passed/);
    dire("PC 2 : le monde est bien celui du PC 1");
    await pc2.arreter();
    await pc2.fermer();

    // Aucun Cloudex ouvert : l'onglet donne le lien lui-même, sans en rouvrir un.
    const lien = await lienInviter(pc2.page);
    if ((lien.split("#invite/")[1] || "").split("@")[0] !== code.split("@")[0]) throw new Error("« Inviter », Cloudex fermé, ne donne pas le lien du serveur");
    if (ouverte()) throw new Error("« Inviter » a rouvert Cloudex au lieu de donner le lien tout seul");
    dire("PC 2 : « Inviter » donne le lien, Cloudex fermé");
  } catch (e) {
    erreur = e;
    if (enCours.page) await enCours.capturer("echec");
    else { if (edge) await edge.close().catch(() => {}); sansVue(captures); }   // l'écran entier, sans masque : pas les onglets
  } finally {
    clearInterval(garde);
    fini = true;
    if (edge) await edge.close().catch(() => {});
    try { await enCours.fermer(); } catch { try { execFileSync("taskkill", ["/F", "/T", "/IM", "Cloudex.exe"], { stdio: "ignore" }); } catch {} }
    if (connexion) connexion.serveur.close();
    for (const pc of [pc1, pc2]) {
      const nom = join(captures, pc.nom.replace(" ", ""));
      writeFileSync(nom + "-appli.txt", taire(pc.journal()));
      writeFileSync(nom + "-paper.txt", taire(pc.console()));
    }
    if (compte) await consomme(compte).then((u) => dire("Quota gratuit consommé, cet essai compris (compteurs en retard de quelques minutes) : " + direConsomme(u)), () => {});
    try { await nettoyer(); } catch (e) { erreur = erreur || e; }
  }
  if (erreur) throw erreur;
  dire("Essai complet réussi.");
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  const quoi = process.argv[2];
  try {
    if (!quoi) throw new Error("usage : node essai-windows.mjs <dossier de travail> | nettoyer");
    await (quoi === "nettoyer" ? nettoyer() : parcours(quoi));
    process.exit(0);
  } catch (e) {
    dire("ECHEC : " + e.message);
    process.exit(1);
  }
}
