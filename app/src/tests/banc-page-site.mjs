// Banc de la page d'un serveur (site/serveur.html) dans un vrai navigateur, sur faux-site.mjs, en quatre
// morceaux à la fois (morceaux.mjs). Sans Playwright et son Chromium, il est sauté : il le dit et rend 0.
// Usage : node banc-page-site.mjs <dépôt> [dossier où écrire des captures]
import { createRequire } from "node:module";
import fs from "node:fs";
import { fauxSite } from "./faux-site.mjs";
import { enMorceaux, tour } from "./morceaux.mjs";
import { attendre, dessiner, fixe, jusqua, laisserPasser, suivre } from "./attente.mjs";

const depot = process.argv[2], captures = process.argv[3] || null;
let chromium;
try { ({ chromium } = createRequire(import.meta.url)("playwright")); }
catch (e) { console.log("Playwright absent : banc de la page du site sauté"); process.exit(0); }
await enMorceaux();
const { serveur, etat, uuid } = fauxSite(depot);
await new Promise((ok) => serveur.listen(0, "127.0.0.1", ok));
const B = "http://127.0.0.1:" + serveur.address().port;
const nav = await chromium.launch();
// Un bouton arrivé depuis moins de GARDE_CLIC (serveur.html) ignore le clic.
const clicHeberger = async (p) => {
  await p.waitForFunction(() => [...document.querySelectorAll(".ap-poste button")].some((b) => b.offsetWidth && /Héberger/.test(b.textContent) && performance.now() - b.depuis >= 600));
  await p.locator(".ap-poste button:visible", { hasText: "Héberger" }).click();
};
// Le runner porte d'autres jobs : une page peut mettre longtemps à s'ouvrir.
const contexteNeuf = async (o) => {
  const c = await nav.newContext(o), fermer = c.close.bind(c); c.setDefaultTimeout(60000);
  c.close = async () => { await c.unrouteAll({ behavior: "ignoreErrors" }); await fermer(); };   // une réponse encore en route arrêtait le banc
  return c;
};

let ok = 0, ko = 0;
const verifie = (nom, cond, detail) => { console.log((cond ? "OK   " : "ECHEC") + " " + nom + (cond ? "" : " : " + JSON.stringify(detail))); cond ? ok++ : ko++; };
// Une page neuve, chargée. Sous 500 px, le navigateur se comporte en
// téléphone.
async function ouvrir(chemin, largeur = 1280) {
  const c = await contexteNeuf({ viewport: { width: largeur, height: 900 }, deviceScaleFactor: captures ? 2 : 1, isMobile: largeur < 500, hasTouch: largeur < 500 });
  await c.route("**/*", (r) => (r.request().url().startsWith(B + "/") ? r.continue() : r.abort()));
  const p = suivre(await c.newPage());
  p.erreurs = [];
  p.on("pageerror", (e) => p.erreurs.push(e.message));
  // Un geste écrit dans une balise (onclick=…) ne part pas : addEventListener.
  p.on("console", (m) => { if (!p.glisse && /Content Security Policy/.test(m.text())) verifie(chemin + " : rien de refusé par la règle de sécurité de la page", false, m.text().slice(0, 200)); });
  await p.goto(B + chemin);
  await attendre(p);
  return p;
}
// La page relit le serveur toutes les 15 s ; revenir sur l'onglet déclenche la même lecture tout de suite.
const sonder = async (p) => { await p.evaluate(() => document.dispatchEvent(new Event("visibilitychange"))); await attendre(p); };
// Capture d'une zone (ou de la fenêtre), seulement si un dossier de captures est donné.
const capture = async (p, nom, zone) => {
  if (!captures) return;
  fs.mkdirSync(captures, { recursive: true });
  await (zone ? p.locator(zone).first() : p).screenshot({ path: captures + "/" + nom + ".png", animations: "disabled" });
};
const fermer = (p) => p.context().close();

// ---------- la page s'affiche ----------
for (const [chemin, jeu] of [["/test", "minecraft"], ["/pal", "palworld"]]) {
  if (!tour()) continue;
  const p = await ouvrir(chemin);
  const r = await p.evaluate(() => ({ jeu: document.body.dataset.jeu, cartes: document.querySelectorAll("#tableauJoueurs li:not(.squelette)").length, squelettes: [...document.querySelectorAll("#page .squelette")].filter((x) => x.offsetParent).length }));
  verifie(chemin + " : la page s'affiche (" + jeu + ")", r.jeu === jeu && r.cartes > 0 && r.squelettes === 0 && !p.erreurs.length, { ...r, erreurs: p.erreurs });
  await fermer(p);
}

// ---------- la fenêtre Cloudex garde les gros styles et scripts (RETENIR et SECOURS, worker.js) ----------
for (const appli of [true, false]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: 1280, height: 900 } });
  if (appli) await c.addInitScript(() => { window.chrome = { webview: { postMessage() {}, addEventListener() {} } }; });
  const p = suivre(await c.newPage()), erreurs = [], reseau = await c.newCDPSession(p);
  await reseau.send("Network.enable");
  const couper = (...urls) => reseau.send("Network.setBlockedURLs", { urls: ["https://*", ...urls] });   // route() se passerait du cache
  await couper();
  p.on("pageerror", (e) => erreurs.push(e.message));
  p.on("console", (m) => { if (/Content Security Policy/.test(m.text())) erreurs.push(m.text().slice(0, 200)); });
  // Rouvrir l'adresse affichée la recharge, donc entière : une page vide entre les deux.
  const lus = async () => { await p.goto("about:blank"); await p.goto(B + "/pal"); await attendre(p); return p.evaluate(() => ({ dedans: document.querySelectorAll("[data-m]").length, gardes: document.querySelectorAll('script[src^="/m/"], link[href^="/m/"]').length, recus: performance.getEntriesByType("resource").filter((r) => r.name.includes("/m/") && r.transferSize).length, cartes: document.querySelectorAll("#tableauJoueurs li:not(.squelette)").length })); };
  const avant = await lus();
  if (appli) await p.waitForFunction(() => [...document.querySelectorAll("[data-m]")].every((e) => document.cookie.includes(e.dataset.m)), null, { timeout: 20000 }).catch(() => {});
  else await laisserPasser(p, 4000, "RETENIR (site/worker.js), qui range les morceaux après le chargement");
  const apres = await lus();
  if (appli) {
    verifie("fenêtre Cloudex, page déjà vue : ses gros styles et scripts viennent du navigateur, et elle s'affiche pareil", avant.dedans > 1 && apres.dedans === 0 && apres.gardes === avant.dedans && apres.recus === 0 && apres.cartes === avant.cartes && !erreurs.length, { avant, apres, erreurs });
    await couper(B + "/m/*");
    await reseau.send("Network.clearBrowserCache");
    const panne = await lus();
    verifie("fenêtre Cloudex, un morceau n'arrive pas : la page revient entière d'elle-même", panne.dedans === avant.dedans && panne.gardes === 0 && panne.cartes === avant.cartes, { panne, erreurs });
    // Le ticket ne sert qu'une fois : la page qu'on abandonne ne doit pas l'avoir pris.
    await c.clearCookies(); await couper(); await reseau.send("Network.clearBrowserCache");
    await p.goto("about:blank"); await p.goto(B + "/entrer#TICKET/pal"); await attendre(p);
    const siens = await p.evaluate(() => [...document.querySelectorAll("script[data-m]")].map((e) => e.dataset.m));
    await c.addCookies([{ name: "cloudex-m", value: siens.join("."), url: B }]);
    await couper(B + "/m/" + siens.at(-1) + ".js");
    const pages = [], tickets = [];
    p.on("request", (q) => { if (q.isNavigationRequest()) pages.push(q.url()); if (q.url().endsWith("/api/compte/entrer")) tickets.push([pages.length, JSON.parse(q.postData()).ticket]); });
    await p.goto("about:blank"); await p.goto(B + "/entrer#TICKET/pal"); await attendre(p);
    verifie("fenêtre Cloudex, un morceau de /entrer n'arrive pas : le ticket sert à la page revenue entière", tickets.length === 1 && tickets[0][1] === "TICKET" && tickets[0][0] === 2, { siens, pages, tickets });
  } else verifie("navigateur ordinaire : la page reste entière", apres.dedans === avant.dedans && apres.gardes === 0 && !(await c.cookies()).some((x) => x.name === "cloudex-m"), { avant, apres });
  await c.close();
}

// ---------- du code glissé dans une page ne part pas, même là où un texte serait mal nettoyé ----------
for (const chemin of ["/", "/test", "/utilitaire", "/entrer"]) {
  if (!tour()) continue;
  const p = await ouvrir(chemin);
  p.glisse = true;
  const r = await p.evaluate(async () => {
    window.__parti = [];
    const d = document.createElement("div"), s = document.createElement("script");
    d.innerHTML = '<img src="x" onerror="__parti.push(1)"><iframe srcdoc="<script>parent.__parti.push(2)</scr' + 'ipt>"></iframe><a href="javascript:__parti.push(3)">x</a>';
    s.textContent = "__parti.push(4)";
    document.body.append(d, s);
    d.querySelector("a").click();
    await new Promise((fin) => setTimeout(fin, 500));   // délai : prouver que rien ne part, même en retard
    return window.__parti;
  });
  verifie(chemin + " : du code glissé dans la page ne part pas", !r.length && !p.erreurs.length, { r, erreurs: p.erreurs });
  await fermer(p);
}

// ---------- un sondage sans changement ne refait rien ----------
for (const chemin of ["/test", "/pal"]) {
  if (!tour()) continue;
  const p = await ouvrir(chemin);
  // Le bandeau de Palpagos part au premier temps mort de la page, parfois après ouvrir() : ce départ-là
  // n'est pas une animation relancée par le sondage.
  if (chemin === "/pal") await p.waitForSelector("#bande.prete", { state: "attached", timeout: 45000 }).catch(() => {});
  await p.evaluate(() => {
    const zones = { cartes: "#tableauJoueurs li", fil: "#fil > li", adresses: "#adresses > *", jeux: "#jeux > *", semaine: "#semaine > *", faits: "#listeFaits > *", progres: "#listeProgres > *", colonnes: "#tableauJoueurs button" };
    window.__avant = Object.fromEntries(Object.entries(zones).map(([k, s]) => [k, [...document.querySelectorAll(s)]]));
    window.__anims = [];
    document.addEventListener("animationstart", (e) => window.__anims.push(e.animationName), true);
  });
  await p.locator("#tableauJoueurs a").nth(1).focus();
  const foyer = await p.evaluate(() => document.activeElement.getAttribute("aria-label"));
  await sonder(p);
  await sonder(p);
  const r = await p.evaluate(() => ({ refaits: Object.entries(window.__avant).filter(([, l]) => !l.length || l.some((x) => !x.isConnected)).map(([k]) => k),
    anims: window.__anims, foyer: document.activeElement.getAttribute("aria-label") }));
  verifie(chemin + " : sondage sans changement, aucun nœud refait", !r.refaits.length, r.refaits);
  verifie(chemin + " : sondage sans changement, aucune animation relancée", !r.anims.length, r.anims);
  verifie(chemin + " : sondage sans changement, le foyer du clavier reste", !!foyer && r.foyer === foyer, [foyer, r.foyer]);
  await fermer(p);
}
// Un changement se voit toujours, et seul ce qui a changé est refait.
if (tour()) {
  const p = await ouvrir("/test");
  await p.evaluate(() => { window.__cartes = [...document.querySelectorAll("#tableauJoueurs li")]; });
  await p.locator("#tableauJoueurs a").first().focus();   // Kenzo, en jeu
  etat.enJeu = ["Tom"];                                 // Kenzo quitte la partie
  await sonder(p);
  const r = await p.evaluate(() => ({ gardees: window.__cartes.filter((x) => x.isConnected).length, total: window.__cartes.length,
    kenzo: [...document.querySelectorAll("#tableauJoueurs a")].find((a) => a.getAttribute("aria-label") === "Fiche de Kenzo").querySelector(".jt-nom small").textContent,
    enLigne: document.querySelector("#enLigne").textContent, foyer: document.activeElement.getAttribute("aria-label") }));
  verifie("un joueur quitte la partie : sa carte et le compteur changent", /^Vu /.test(r.kenzo) && r.enLigne === "1", r);
  verifie("un joueur quitte la partie : seule sa carte est refaite", r.gardees === r.total - 1, r);
  verifie("un joueur quitte la partie : le foyer du clavier passe à sa nouvelle carte", r.foyer === "Fiche de Kenzo", r);
  // Une adresse change : sa ligne est refaite, et le choix du jeu agit bien sur les lignes en place.
  etat.adresses = { java: "nouvelle.exemple.fr", bedrock: "survie.wdn.gg" };
  await p.evaluate(() => window.CloudexServeur.adresses());   // relue quand l'hôte change
  await sonder(p);
  const choisies = () => p.evaluate(() => [...document.querySelectorAll("#adresses .adresse.choisie dd")].map((x) => x.textContent));
  await p.locator("#jeux button", { hasText: "Bedrock" }).click();
  const bedrock = await choisies();
  await p.locator("#jeux button", { hasText: "Java" }).click();
  const java = await choisies();
  verifie("une adresse change : le choix du jeu montre une seule adresse, la bonne", bedrock.join() === "survie.wdn.gg" && java.join() === "nouvelle.exemple.fr", { bedrock, java });
  etat.enJeu = ["Tom", "Kenzo"];
  etat.adresses = { java: "survie.exemple.fr", bedrock: "survie.wdn.gg" };
  await fermer(p);
}

// ---------- l'adresse demande le code ----------
if (tour()) {
  const garde = etat.adresses; etat.adresses = null;
  const p = await ouvrir("/test");
  const cachee = !(await p.content()).includes("survie.exemple.fr");
  await p.locator("#voirAdresse").click();
  await capture(p, "adresse-code");
  await p.locator(".adresse-form input").fill("AAAA-BBBB-CCCC"); await p.keyboard.press("Enter"); await attendre(p);
  await sonder(p);   // le sondage n'efface pas ce qu'on tape
  const rate = await p.locator(".adresse-form .erreur").innerText(), tape = await p.locator(".adresse-form input").inputValue();
  await p.locator(".adresse-form input").fill("https://cloudex.exemple.fr/test#invite/ABCD-EFGH-JKMN@cloudex-7f3k2p"); await p.keyboard.press("Enter"); await attendre(p);
  const vue = await p.locator("#adresses dd").first().innerText();
  await p.reload(); await attendre(p);
  const gardee = await p.locator("#adresses dd").count();
  verifie("adresse : cachée, un mauvais code le dit, le bon la montre et reste", cachee && /invitation/.test(rate) && tape === "AAAA-BBBB-CCCC" && vue === "survie.exemple.fr" && gardee === 1 && !p.erreurs.length, { cachee, rate, tape, vue, gardee, erreurs: p.erreurs });
  etat.adresses = garde;
  await fermer(p);
}

// ---------- la carte du monde ----------
if (tour()) {
  // Un repère à 90 000 blocs : la carte s'ouvre quand même sur la base (elle s'ouvrait à mi-chemin, sur du vide).
  const avant = etat.reperes;
  etat.reperes = [...avant, { id: "r2", nom: "Loin", type: "autre", dim: "overworld", x: 90000, y: 64, z: 0 }];
  const p = await ouvrir("/test");
  await p.locator("#carteMonde").scrollIntoViewIfNeeded(); await attendre(p);
  const dessines = await p.evaluate(() => {
    const c = document.querySelector("#carteCanvas"), o = new Uint32Array(c.getContext("2d").getImageData(0, 0, c.width, c.height).data.buffer);
    return o.filter((v) => v !== o[0]).length;
  });
  verifie("carte : un repère très loin ne la fait pas s'ouvrir sur du vide", dessines > 0, dessines);
  // Un monde plus récent arrive toutes les 2 minutes : la carte ne bouge pas sous les yeux.
  await p.evaluate(() => document.querySelector("#listeReperes .nom").click());
  const bulle = () => p.evaluate(() => { const b = document.querySelector("#bulleCarte"); return b.hidden ? null : b.style.left + " " + b.style.top; });
  const pose = await fixe(p, bulle);
  etat.generation++; await sonder(p);
  verifie("carte : un monde plus récent ne déplace pas la vue", pose && pose === await bulle(), [pose, await bulle()]);
  // Un filtre éteint le reste à la visite suivante, et « Tout voir » ne cadre plus que ce qui est affiché.
  const coordonnees = async () => { const r = await p.locator("#carteCanvas").boundingBox(); await p.mouse.move(r.x + r.width / 2, r.y + 9); await p.mouse.move(r.x + r.width / 2, r.y + 8); return p.locator("#carteCoord").textContent(); };
  await p.locator("#zoomTout").click();
  const large = await fixe(p, coordonnees);
  await p.locator("#ouvrirFiltres").click(); await p.locator("#listeFiltres button").first().click();
  const serre = await fixe(p, coordonnees);
  await p.reload(); await attendre(p);
  const eteint = await p.locator("#listeFiltres button").first().getAttribute("aria-pressed");
  verifie("carte : les repères cachés le restent, et « Tout voir » se resserre sur le reste", /^X 4\d{4} /.test(large) && /^X -?\d{1,3} /.test(serre) && eteint === "false", [large, serre, eteint]);
  // Un monde où personne n'est allé : dézoomer balayait des millions de cases vides et figeait l'onglet.
  await p.locator("#dimensions button").nth(1).click(); await attendre(p);
  const debut = Date.now();
  for (let i = 0; i < 13; i++) await p.locator("#zoomMoins").click();
  verifie("carte vide : dézoomer à fond ne fige pas la page", Date.now() - debut < 8000, Date.now() - debut);
  etat.generation--; etat.reperes = avant;
  await fermer(p);
}

// ---------- pannes passagères et fiche introuvable ----------
if (tour()) {
  // La carte et les progrès échouent une fois : ils reviennent au sondage suivant.
  etat.echecs["/api/carte"] = 1; etat.echecs["/api/progres"] = 1;
  let p = await ouvrir("/test");
  await sonder(p);
  let r = await p.evaluate(() => ({ carte: !document.querySelector("#carte").hidden, progres: !document.querySelector("#progres").hidden, forme: JSON.parse(localStorage.getItem("cloudex-forme-test") || "{}").carte }));
  verifie("carte et progrès en panne une fois : revenus au sondage suivant", r.carte && r.progres, r);
  verifie("carte en panne : « pas de carte » n'est pas retenu dans le navigateur", r.forme !== false, r);
  await fermer(p);

  // Le serveur ne répond pas au premier affichage : la page le dit, puis se remplit toute seule.
  etat.echecs["/api/serveur"] = 99;
  p = await ouvrir("/test");
  r = await p.evaluate(() => document.querySelector("#etatSous").textContent.trim());
  verifie("serveur sans réponse au premier affichage : la page le dit", r === "Pas de réponse", r);
  await capture(p, "015-serveur-sans-reponse");
  etat.echecs["/api/serveur"] = 0;
  await sonder(p);
  r = await p.evaluate(() => ({ cartes: document.querySelectorAll("#tableauJoueurs li:not(.squelette)").length, sous: document.querySelector("#etatSous").textContent }));
  verifie("serveur revenu : la page se remplit, le message s'en va", r.cartes === 5 && !/réponse/.test(r.sous), r);
  await fermer(p);

  // Monde Palworld illisible : un message juste, pas de squelettes qui restent.
  etat.palIllisible = true;
  p = await ouvrir("/pal");
  await sonder(p);
  r = await p.evaluate(() => ({ texte: document.querySelector("#joueursVide").textContent, squelettes: [...document.querySelectorAll("#page .squelette")].filter((x) => x.offsetParent).length }));
  verifie("monde Palworld illisible : message sans promesse d'un essai « dans un moment »", /monde n’a pas pu être lu/.test(r.texte) && !/dans un moment/.test(r.texte), r);
  verifie("monde Palworld illisible : aucun squelette ne reste", r.squelettes === 0, r);
  await capture(p, "015-palworld-illisible");
  etat.palIllisible = false;
  await fermer(p);

  // Fiche d'un joueur qui n'existe pas : ni squelette, ni chiffres d'un autre.
  const fiche = (p) => p.evaluate(() => { const vus = (s) => [...document.querySelectorAll(s)].filter((x) => x.offsetParent).length;
    const h1 = document.querySelector("#ficheAbsente h1");   // l'écran « Joueur introuvable »
    return { nom: h1 && h1.offsetParent ? h1.textContent : "", titre: document.title, squelettes: vus("#fiche .squelette") + vus("#fiche .ebauche"),
      reste: ["fichePuces", "ficheTuiles", "vueStuff", "vueInventaire", "vueStats", "vueProgres"].map((id) => document.getElementById(id)).filter((x) => x.offsetParent && x.textContent.trim()).map((x) => x.id) }; });
  const propre = (r) => r.nom === "Joueur introuvable" && r.squelettes === 0 && !r.reste.length && !/Kenzo|Jean Michel/.test(r.titre);
  p = await ouvrir("/test#joueur/" + uuid(99));
  r = await fiche(p);
  verifie("Minecraft, joueur introuvable (lien direct) : pas de squelette", propre(r), r);
  await fermer(p);
  p = await ouvrir("/test#joueur/" + uuid(2));
  await p.locator("#vueMorts").scrollIntoViewIfNeeded();
  await p.evaluate((u) => { location.hash = "#joueur/" + u; }, uuid(99));
  await attendre(p);
  r = await fiche(p);
  verifie("Minecraft, joueur introuvable après la fiche d'un autre : rien de l'autre", propre(r), r);
  await capture(p, "015-fiche-introuvable-minecraft");
  await p.evaluate((u) => { location.hash = "#joueur/" + u; }, uuid(2));
  await attendre(p);
  r = await p.evaluate(() => ({ nom: document.querySelector("#ficheNom").textContent, onglets: !!document.querySelector("#partieStuff").offsetParent && !!document.querySelector("#ficheDate").offsetParent, corps: !!document.querySelector("#ficheCorps img") && !!document.querySelector("#ficheCorps").offsetParent, cases: document.querySelectorAll("#vueStuff .slot").length }));
  verifie("puis une vraie fiche : elle revient entière", r.nom === "Kenzo" && r.onglets && r.corps && r.cases > 30, r);
  await fermer(p);
  p = await ouvrir("/pal#joueur/" + "1".repeat(32));
  await p.evaluate(() => { location.hash = "#joueur/" + "9".repeat(32); });
  await attendre(p);
  r = await fiche(p);
  verifie("Palworld, joueur introuvable après la fiche d'un autre : rien de l'autre", propre(r), r);
  await capture(p, "015-fiche-introuvable-palworld");
  await fermer(p);
  // Les joueurs sont en panne : ce n'est pas « introuvable », la fiche attend puis s'affiche.
  etat.echecs["/api/joueurs"] = 1;
  p = await ouvrir("/test#joueur/" + uuid(2));
  r = await p.evaluate(() => document.querySelector("#ficheNom").textContent);
  verifie("fiche pendant une panne des joueurs : pas « introuvable »", r !== "Joueur introuvable", r);
  await sonder(p); await sonder(p);
  r = await p.evaluate(() => document.querySelector("#ficheNom").textContent);
  verifie("fiche après la panne : le joueur s'affiche", r === "Kenzo", r);
  await fermer(p);
}

// ---------- chargement sans saut ----------
{
  // Les sauts de mise en page (layout-shift), notés dès l'ouverture avec la zone de la page qui a bougé.
  const observer = () => {
    window.__sauts = [];
    // Une image coupée par ce banc s'efface quand son échec arrive : rien ne bouge autour, ce n'est pas un saut
    // (ce qui bougerait à cause d'elle garde une place, donc compte).
    const parti = (e) => e.sources.length > 0 && e.sources.every((x) => !x.currentRect.width && !x.currentRect.height);
    new PerformanceObserver((l) => { for (const e of l.getEntries()) if (!parti(e)) window.__sauts.push({ v: e.value, ou: (e.sources || []).map((s) => {
      const n = s.node && (s.node.nodeType === 1 ? s.node : s.node.parentElement), z = n && n.closest("section[id], main[id], header");
      return z ? z.id || z.tagName : n ? n.tagName : "?"; }) }); }).observe({ type: "layout-shift", buffered: true });
  };
  // Textes du jeu (titres et descriptions des progrès) : la page les prend chez mcasset, coupé ici.
  // Des descriptions d'une ligne, de deux lignes, et une absente, comme dans le vrai jeu.
  const LANGUE = {};
  ["mine_stone", "upgrade_tools", "smelt_iron", "iron_tools", "mine_diamond", "enchant_item", "shiny_gear", "lava_bucket", "form_obsidian", "enter_the_nether",
    "cure_zombie_villager", "follow_ender_eye", "enter_the_end", "obtain_armor", "deflect_arrow"].forEach((id, i) => {
    LANGUE["advancements.story." + id + ".title"] = "Progrès " + (i + 1);
    if (i !== 4) LANGUE["advancements.story." + id + ".description"] = i % 3 ? "Fabriquez une meilleure pioche." : "Minez de la roche avec votre nouvelle pioche, puis rapportez-la au campement des potes avant la nuit.";
  });
  // Un contexte (le stockage du navigateur y reste d'une page à l'autre), appels /api/ ralentis au besoin.
  async function contexte(largeur = 1280, attente = 0) {
    const c = await contexteNeuf({ viewport: { width: largeur, height: 900 }, deviceScaleFactor: captures ? 2 : 1, isMobile: largeur < 500, hasTouch: largeur < 500 });
    await c.addInitScript(observer);
    await c.route("**/*", async (r) => {
      const u = r.request().url();
      if (/^https:\/\/assets\.mcasset\.cloud\/.*\/lang\/fr_fr\.json$/.test(u)) return r.fulfill({ contentType: "application/json", headers: { "access-control-allow-origin": "*" }, body: JSON.stringify(LANGUE) });
      if (!u.startsWith(B + "/")) return r.abort();
      if (attente && u.startsWith(B + "/api/")) await new Promise((ok) => setTimeout(ok, attente));
      return r.continue().catch(() => {});
    });
    return c;
  }
  async function page(c, chemin, chargee = true) {
    const p = suivre(await c.newPage());
    p.erreurs = [];
    p.on("pageerror", (e) => p.erreurs.push(e.message));
    await p.goto(B + chemin);
    if (chargee) await attendre(p);
    return p;
  }
  const sauts = (p, zone) => p.evaluate((zone) => Math.round(window.__sauts.filter((s) => !zone || s.ou.includes(zone)).reduce((t, s) => t + s.v, 0) * 10000) / 10000, zone || null);
  const KENZO = uuid(2);
  let c, p, r;

  if (tour()) {
  // 1 et 2. Les joueurs échouent une fois : le tableau et les progrès attendent en squelette.
  etat.echecs["/api/joueurs"] = 1;
  p = await ouvrir("/test");
  r = await p.evaluate(() => ({ squelettes: document.querySelectorAll("#tableauJoueurs .squelette").length, phrase: !document.querySelector("#joueursVide").hidden,
    progres: !document.querySelector("#progres").hidden, progresSq: document.querySelectorAll("#listeProgres .squelette").length, comptes: document.querySelector("#listeProgres").textContent }));
  verifie("joueurs en panne : les squelettes des joueurs restent", r.squelettes > 0 && !r.phrase, r);
  verifie("joueurs en panne : les progrès restent en squelette", r.progres && r.progresSq > 0 && !/0\/15/.test(r.comptes), r);
  await fermer(p);

  // Les progrès échouent une fois (ils sont relus au sondage suivant) : leur squelette reste aussi.
  etat.echecs["/api/progres"] = 1;
  p = await ouvrir("/test");
  r = await p.evaluate(() => ({ progres: !document.querySelector("#progres").hidden, progresSq: document.querySelectorAll("#listeProgres .squelette").length }));
  verifie("progrès en panne une fois : leur squelette reste en attendant", r.progres && r.progresSq > 0, r);
  await fermer(p);

  // 3. À leur retour, tout se remplit sur place (la forme d'une visite normale est déjà retenue).
  c = await contexte();
  p = await page(c, "/test");
  await p.close();
  etat.echecs["/api/joueurs"] = 1;
  p = await page(c, "/test");
  const place = () => p.evaluate(() => ({ haut: document.documentElement.scrollHeight, titre: Math.round(document.querySelector("#titreProgres").getBoundingClientRect().top + scrollY),
    cartes: document.querySelectorAll("#tableauJoueurs li:not(.squelette)").length, comptes: document.querySelector("#listeProgres").textContent }));
  const avant = await place();
  await capture(p, "036-joueurs-en-panne");
  await sonder(p); await sonder(p);
  const apres = await place();
  verifie("joueurs revenus : tout se remplit sur place", avant.cartes === 0 && apres.cartes === 5 && /Minecraft1\/15/.test(apres.comptes) && Math.abs(apres.titre - avant.titre) <= 2 && Math.abs(apres.haut - avant.haut) <= 2, { avant, apres });
  await c.close();

  // 4. Trois lectures ratées de suite : la page le dit, les squelettes s'en vont.
  etat.echecs["/api/joueurs"] = 3;
  p = await ouvrir("/test");
  await sonder(p); await sonder(p);
  r = await p.evaluate(() => ({ phrase: document.querySelector("#joueursVide").hidden ? "" : document.querySelector("#joueursVide").textContent, squelettes: document.querySelectorAll("#tableauJoueurs .squelette").length,
    progres: !document.querySelector("#progres").hidden, bouton: !document.querySelector("#tousJoueurs").hidden }));
  verifie("joueurs en panne trois fois de suite : la phrase le dit", /Les joueurs n’ont pas pu être lus/.test(r.phrase) && r.squelettes === 0 && !r.progres && !r.bouton, r);
  etat.echecs["/api/joueurs"] = 0;
  await fermer(p);
  }

  // 5. À la deuxième visite, les squelettes ont déjà la hauteur de ce qui les remplace.
  if (tour()) {
    c = await contexte(390, 300);
    p = await page(c, "/test");
    await p.close();
    p = await page(c, "/test", false);
    const ZONES = ["#semaine", "#recap", "#faits", "#joueurs", "#listeProgres"], mesure = () => p.evaluate((zones) => ({ hauts: zones.map((z) => Math.round(document.querySelector(z).getBoundingClientRect().height)), squelettes: document.querySelectorAll("#page .squelette").length }), ZONES);
    const vide = await mesure();
    await attendre(p);
    const plein = await mesure();
    r = { vide, plein, sauts: (await Promise.all(["semaine", "recap", "faits", "joueurs", "progres"].map((z) => sauts(p, z)))).reduce((x, y) => x + y) };
    verifie("la 2e visite ne bouge pas", vide.squelettes > 0 && plein.squelettes === 0 && vide.hauts.join() === plein.hauts.join() && r.sauts === 0, r);
    await c.close();
  }

  // 5 bis. Le récap du mois, du premier écran au dernier, puis celui d'un joueur par sa clé : chaque écran tient sur un téléphone.
  for (const [chemin, ecrans] of [["/test", 8], ["/palpagos", 8]]) if (tour()) {
    c = await contexte(375);
    p = await page(c, chemin);
    await p.setViewportSize({ width: 375, height: 667 });
    await p.locator("#recap").click();
    await p.waitForSelector("dialog.wr[open] .wr-dedans", { timeout: 20000 });
    const vus = [], lire = () => p.evaluate(() => { const a = document.querySelector(".wr-dedans").getBoundingClientRect(), b = document.querySelector(".wr-scene").getBoundingClientRect(); return { texte: document.querySelector(".wr-dedans").textContent, tient: a.top >= b.top && a.bottom <= b.bottom && document.querySelector(".wr-dedans").scrollWidth <= Math.ceil(a.width) }; });
    for (let i = 0; i < 12 && await p.locator("dialog.wr[open]").count(); i++) {
      vus.push(await lire());
      if (vus.length === ecrans - 1) await capture(p, "037-recap-cles" + chemin.replace("/", "-"));
      await p.keyboard.press("ArrowRight");
    }
    await p.locator("#recap").click();
    await p.waitForSelector("dialog.wr[open]");
    for (let i = 0; i < ecrans - 2; i++) await p.keyboard.press("ArrowRight");
    await p.locator(".wr-cle").first().click();
    const joueur = await lire();
    r = { vus, joueur };
    verifie("récap du mois " + chemin + " : tous les écrans, sans rien qui déborde, et celui d'un joueur", vus.length === ecrans && vus.every((v) => v.tient && !/undefined|object|NaN|null/.test(v.texte)) && /^(Tom|Jean Michel)Son mois/.test(joueur.texte), r);
    await c.close();
  }

  // 6. Fiche d'un joueur en jeu, sur téléphone : rien ne saute pendant le chargement. À 375 px, là où la puce
  // « En jeu » faisait passer la rangée sur deux lignes.
  if (tour()) {
    c = await contexte(375, 300);
    p = await page(c, "/test#joueur/" + KENZO, false);
    await p.waitForFunction(() => document.querySelectorAll("#vueStuff .slot").length > 30 && !document.querySelector("#vueStuff .stuff.squelette"), null, { timeout: 45000 }).catch(() => {});
    await attendre(p);
    r = { sauts: await sauts(p), ...(await p.evaluate(() => ({ nom: document.querySelector("#ficheNom").textContent, ligne: document.querySelector("#ficheLigne").innerText.trim(),
      puces: [...document.querySelectorAll("#fichePuces .puce")].filter((x) => x.offsetParent).map((x) => x.textContent), haut: document.querySelector("#fichePuces").getBoundingClientRect().height,
      large: document.documentElement.scrollWidth - window.innerWidth, detail: window.__sauts.filter((s) => s.v > 0.001) }))) };
    verifie("fiche d'un joueur en jeu sur téléphone : aucun saut", r.nom === "Kenzo" && r.sauts < 0.001 && r.large <= 0 && r.ligne === "En jeu" && r.puces.length === 2 && !r.puces.includes("En jeu"), r);
    await capture(p, "036-fiche-en-jeu-telephone");
    await c.close();
  }
  if (tour()) {
  // Sur PC rien ne change : la puce « En jeu » reste, la ligne sous le nom reste vide.
  p = await ouvrir("/test#joueur/" + KENZO);
  r = await p.evaluate(() => ({ ligne: document.querySelector("#ficheLigne").innerText.trim(), puces: [...document.querySelectorAll("#fichePuces .puce")].filter((x) => x.offsetParent).map((x) => x.textContent) }));
  verifie("fiche d'un joueur en jeu sur PC : la puce « En jeu » reste", r.ligne === "" && r.puces[0] === "En jeu" && r.puces.length === 3, r);
  await fermer(p);
  }

  // 7 à 10. « Joueur introuvable » : le titre centré et les joueurs du serveur, rien d'autre.
  const absente = (p) => p.evaluate(() => {
    // Le centre de la fenêtre : celui de la page, sans la place gardée à droite pour la barre de défilement.
    const f = document.querySelector("#fiche"), a = document.querySelector("#ficheAbsente"), L = document.body.getBoundingClientRect().width;
    const vus = [...f.children].filter((x) => x.offsetParent).map((x) => x.id || x.className);
    if (!a) return { vus, bloc: false };
    const h1 = a.querySelector("h1"), liens = [...a.querySelectorAll('a[href^="#joueur/"]')], noms = liens.map((l) => l.textContent);
    let reste = a.textContent;
    for (const n of noms) reste = reste.replace(n, "");
    const t = h1 && h1.getBoundingClientRect();
    return { vus, bloc: true, titre: h1 && h1.textContent, noms, tetes: liens.filter((l) => l.querySelector(".tete")).length, pals: liens.filter((l) => l.querySelector(".tete.pal")).length, reste,
      ecart: t ? Math.round(Math.abs((t.left + t.right) / 2 - L / 2) * 10) / 10 : null, large: document.documentElement.scrollWidth - window.innerWidth,
      depassent: liens.filter((l) => { const b = l.getBoundingClientRect(), n = l.lastElementChild.getBoundingClientRect(); return b.left < 0 || b.right > L || n.right > b.right; }).length };
  });
  const NOMS_MC = ["Tom", "Kenzo", "Mae", "Lina", "Wwwwwwwwwwwwwwww", "BedrockJoueur", "Sami", "Noa", "Ilyes", "Jade", "Leo", "Zoe"];
  const centre = (r, n) => r.bloc && r.vus.join() === "retour,ficheAbsente" && r.titre === "Joueur introuvable" && r.noms.length === n && r.tetes === n && r.reste === "Joueur introuvable"
    && r.ecart !== null && r.ecart < 2 && r.large <= 0 && r.depassent === 0;
  for (const largeur of [1280, 390]) {
    if (!tour()) continue;
    p = await ouvrir("/test#joueur/inconnu", largeur);
    r = await absente(p);
    verifie("joueur introuvable : titre centré et joueurs du serveur (" + largeur + " px)", centre(r, 12) && r.pals === 0 && r.noms.slice().sort().join() === NOMS_MC.slice().sort().join() && !p.erreurs.length, { ...r, erreurs: p.erreurs });
    await capture(p, "036-introuvable-minecraft-" + largeur);
    if (largeur === 1280) {
      // 8. Un clic sur un joueur ouvre sa fiche ; « Tous les joueurs » ramène à la page.
      await p.locator("#ficheAbsente a", { hasText: "Kenzo" }).click({ timeout: 2000 }).catch(() => {});
      await attendre(p);
      r = await p.evaluate(() => ({ lien: location.hash, bloc: !!(document.querySelector("#ficheAbsente") || {}).offsetParent, nom: document.querySelector("#ficheNom").textContent,
        entiere: ["#fiche .fiche-tete", "#fiche .retour", "#partieStuff", "#ficheDate"].every((q) => document.querySelector(q).offsetParent) }));
      await p.locator("#fiche .retour").click();
      await attendre(p);
      r.page = await p.evaluate(() => !document.querySelector("#page").hidden && document.querySelector("#fiche").hidden);
      verifie("joueur introuvable : un clic sur un joueur ouvre sa fiche entière", r.lien === "#joueur/" + KENZO && !r.bloc && r.entiere && r.nom === "Kenzo" && r.page, r);
    }
    await fermer(p);
    // 9. Pareil sur Palworld : ses trois joueurs, avec leur meilleur pal en avatar.
    p = await ouvrir("/palpagos#joueur/inconnu", largeur);
    r = await absente(p);
    verifie("Palworld, joueur introuvable : titre centré et joueurs du serveur (" + largeur + " px)", centre(r, 3) && r.pals === 3 && r.noms.slice().sort().join() === "Jean Michel,Maé,Tom" && !p.erreurs.length, { ...r, erreurs: p.erreurs });
    await capture(p, "036-introuvable-palworld-" + largeur);
    await fermer(p);
  }
}

// ---------- bulles des objets et stats des pals sur téléphone ----------
if (tour()) {
  const largeur = 360;   // le plus étroit
  // La bulle de l'objet qui a le foyer : ses bords, et la largeur de la page (elle ne doit pas s'élargir).
  const bulle = (p) => p.evaluate(() => { const c = document.activeElement, b = c.querySelector(".bulle, .pw-bulle"), r = b ? b.getBoundingClientRect() : { left: -1, right: -1 }, s = c.getBoundingClientRect();
    const cache = b && Math.min(r.right, s.right) - Math.max(r.left, s.left) > s.width / 2 && Math.min(r.bottom, s.bottom) - Math.max(r.top, s.top) > s.height / 2;
    return { gauche: Math.round(r.left), droite: Math.round(r.right), cache, page: Math.max(document.documentElement.scrollWidth, window.innerWidth), ecran: document.documentElement.clientWidth }; });
  // Dans l'écran, sans élargir la page, et sans recouvrir la case qu'elle décrit.
  const dedans = (r) => r.gauche >= 0 && r.droite > r.gauche && r.droite <= r.ecran && r.page <= r.ecran && !r.cache;
  let p = await ouvrir("/test#joueur/" + uuid(1), largeur);
  for (const [nom, cases, i, image] of [["5e case de la barre", "#vueStuff .grille-inv.barre .slot", 4], ["9e case de la barre", "#vueStuff .grille-inv.barre .slot", 8, "024-minecraft-barre"],
    ["9e case de l'inventaire (nom long)", "#vueStuff .grille-inv:not(.barre):not(.col) .slot", 8, "024-minecraft-inventaire"]]) {
    await p.locator(cases).nth(i).focus();   // comme un appui du doigt : la case prend le foyer, sa bulle se montre
    await p.locator(cases).nth(i).evaluate((e) => e.scrollIntoView({ block: "center" }));
    await attendre(p);
    const r = await bulle(p);
    verifie(largeur + " px, Minecraft, bulle de la " + nom + " : dans l'écran, page pas élargie", dedans(r), r);
    if (image) await capture(p, image);
  }
  await fermer(p);
  p = await ouvrir("/pal#joueur/" + "1".repeat(32), largeur);
  const stats = await p.evaluate(() => { const l = [...document.querySelectorAll(".pw-stats dd")]; return l.length ? l.filter((x) => x.scrollWidth > x.clientWidth).map((x) => x.textContent) : null; });
  verifie(largeur + " px, Palworld, stats d'un pal : aucune ne sort de sa case", stats && !stats.length, stats);
  await capture(p, "024-palworld-stats", ".pw-stats");
  await p.locator("#vueInventaire").scrollIntoViewIfNeeded();
  await p.mouse.move(1, 1);   // la souris ne reste pas au-dessus d'une case (sa bulle se montrerait aussi)
  await attendre(p);
  const parRangee = await p.evaluate(() => { const c = [...document.querySelectorAll(".pw-sac .pw-case")], y = c[0].getBoundingClientRect().top; return c.filter((x) => x.getBoundingClientRect().top === y).length; });
  for (const [nom, i] of [["1re case du sac", 0], ["dernière case de la 1re rangée du sac", parRangee - 1]]) {
    await p.locator(".pw-sac .pw-case").nth(i).focus();
    await p.locator(".pw-sac .pw-case").nth(i).evaluate((e) => e.scrollIntoView({ block: "center" }));
    await attendre(p);
    const r = await bulle(p);
    verifie(largeur + " px, Palworld, bulle de la " + nom + " : dans l'écran, page pas élargie", dedans(r), r);
    await capture(p, "024-palworld-sac-" + (i ? "fin" : "debut"));
  }
  await fermer(p);
}
// Sur un grand écran rien ne bouge : la bulle reste à côté de son objet, sans décalage.
if (tour()) {
  const p = await ouvrir("/test#joueur/" + uuid(1));
  await p.locator("#vueStuff .grille-inv.barre .slot").nth(8).focus();
  await attendre(p);
  const r = await p.evaluate(() => { const c = document.activeElement, b = c.querySelector(".bulle"); return { ecart: Math.round(b.getBoundingClientRect().left - c.getBoundingClientRect().left), dx: b.style.getPropertyValue("--dx") }; });
  verifie("1280 px, Minecraft : la bulle reste à côté de son objet", r.ecart > 0 && (r.dx === "" || r.dx === "0px"), r);
  await fermer(p);
}

// Enclume de l'Utilitaire (calcul par objectif) : deux mêmes niveaux se fusionnent (IV + IV = V), deux
// objets pareils aussi ; rien n'est « à trouver » quand l'inventaire suffit, et le verdict le dit.
for (const [nom, voulus, inventaire, attendu] of [
  ["pioche Efficacité IV + livre Efficacité IV", { pioche: { efficiency: 5, unbreaking: 3 } },
    [{ slot: 0, id: "diamond_pickaxe", ench: [["efficiency", 4]], repare: 1 }, { slot: 9, id: "enchanted_book", ench: [["efficiency", 4]] }, { slot: 10, id: "enchanted_book", ench: [["unbreaking", 3]] }],
    ["Pioche", "Efficacité V", "Solidité III"]],
  ["deux épées Tranchant IV", { epee: { sharpness: 5, looting: 3, fire_aspect: 2 } },
    [{ slot: 0, id: "netherite_sword", ench: [["sharpness", 4], ["looting", 3]] }, { slot: 1, id: "netherite_sword", ench: [["sharpness", 4], ["fire_aspect", 2]], repare: 1 }],
    ["Épée", "Tranchant V", "Butin III", "Aura de feu II"]],
]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: 1280, height: 900 } });
  await c.route("**/*", (r) => (r.request().url().startsWith(B + "/") ? r.continue() : r.abort()));
  await c.addInitScript(([v, inv]) => { localStorage.setItem("cloudex-enclume-voulus", JSON.stringify(v)); window.inventaireEnclume = { direct: true, joueur: "Tom", serveur: "Survie", inventaire: inv }; }, [voulus, inventaire]);
  const p = suivre(await c.newPage());
  const erreurs = [];
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.goto(B + "/utilitaire#enclume");
  await attendre(p);
  const r = await p.evaluate(() => ({ verdict: document.querySelector(".enc-verdict b")?.textContent, trouver: !!document.querySelector(".enc-manque"), fin: JSON.parse(document.querySelector(".bulle-fixe")?.dataset.lignes || "[]").sort() }));
  verifie("Enclume, " + nom + " : tout vient de l'inventaire, objet fini attendu", !erreurs.length && / peut y arriver$/.test(r.verdict) && !r.trouver && JSON.stringify(r.fin) === JSON.stringify(attendu.sort()), { erreurs, ...r });
  await c.close();
}

// Carte de l'Utilitaire Palworld : redessiner des milliers de repères à chaque lettre fige un téléphone.
if (tour()) {
  const c = await contexteNeuf({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
  await c.route("**/*", (r) => {
    const u = new URL(r.request().url()), donnees = /^\/utilitaire\/(palworld(?:-carte)?)\.json$/.exec(u.pathname);
    if (donnees) return r.fulfill({ path: depot + "/site/utilitaire-" + donnees[1] + ".json" });
    return u.origin === B ? r.continue() : r.abort();
  });
  const p = suivre(await c.newPage());
  await p.goto(B + "/utilitaire?jeu=palworld#carte"); await p.locator(".pw-repere").first().waitFor(); await attendre(p);
  const combien = () => p.locator(".pw-repere").count(), avant = await combien();
  await p.evaluate(() => { window.__repere = document.querySelector(".pw-repere"); });
  await p.locator("#pwCartePal").pressSequentially("lam");
  verifie("Carte de Palworld : une lettre cherchée ne redessine pas les repères (carteMaj)", await p.evaluate(() => window.__repere.isConnected), null);
  await p.locator("#pwCartePal").press("Escape");   // la liste des suggestions couvre les couches
  await p.locator('[data-couche="tour"]').click();
  const sansTours = await combien();
  await p.evaluate(() => { location.hash = "#pals"; }); await p.locator("#pwGrille").waitFor();
  await p.evaluate(() => { location.hash = "#carte"; }); await p.locator("#pwPlan").waitFor(); await attendre(p);
  verifie("Carte de Palworld : les repères suivent les couches choisies et reviennent avec l'onglet", sansTours > 0 && sansTours < avant && (await combien()) === sansTours, { avant, sansTours, apres: await combien() });
  await c.close();
}

// ---------- l'Utilitaire suit le jeu du serveur ----------
for (const [id, visiteur, cadre] of [["survie", "/utilitaire?version=26.2", "/utilitaire?version=26.2&id=survie&joueur=Tom&appli"], ["pal", "/utilitaire?jeu=palworld", "/utilitaire?jeu=palworld&appli"], ["pvp", null, null], ["pvp-ancien", null, null]]) {
  if (!tour()) continue;
  for (const relie of [false, true]) {
    const c = await contexteNeuf({ viewport: { width: 1280, height: 800 } });
    await c.route("**/*", (r) => {
      const u = new URL(r.request().url());
      if (u.origin !== B) return r.abort();
      if (u.pathname === "/api/compte" && relie) return r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: [id], pcs: [] } });
      return r.continue();
    });
    const p = suivre(await c.newPage());
    await p.goto(B + "/" + id); await attendre(p);
    let vu;
    if (relie) {
      const b = p.locator(".pl-pages button", { hasText: "Utilitaire" });
      if (cadre) { await b.click(); vu = await p.locator(".pl-cadre iframe").getAttribute("src"); }
      else vu = await b.waitFor({ state: "detached", timeout: 10000 }).then(() => null, () => "Utilitaire encore au menu");   // le menu se redessine chaque seconde
    } else vu = await p.evaluate(() => { const a = document.querySelector(".onglets .util"); return a.offsetHeight ? a.getAttribute("href") : null; });
    if (relie && cadre) {   // sinon deux barres de défilement côte à côte
      const defile = () => p.evaluate(() => getComputedStyle(document.documentElement).overflowY !== "hidden"), dessous = await defile();
      await p.locator(".pl-pages button").first().click(); const seule = await defile();
      await p.locator(".pl-pages button", { hasText: "Utilitaire" }).click();
      verifie("menu de /" + id + " : un écran ouvert par-dessus la page l'empêche de défiler", !dessous && seule, { dessous, seule });
    }
    if (relie && cadre) {   // la même page rechargée : la version du monde arrive après
      await p.reload(); await p.locator(".pl-cadre iframe").waitFor({ state: "attached" });
      const encore = await p.locator(".pl-cadre iframe").getAttribute("src");
      verifie("Utilitaire de /" + id + " : page rechargée, mêmes outils", encore === cadre, encore);
    }
    verifie("Utilitaire de /" + id + (relie ? ", dans le menu" : ", pour un visiteur") + " : les outils de son jeu, rien en PvP", vu === (relie ? cadre : visiteur), vu);
    await c.close();
  }
}

// ---------- mes serveurs, en bas du menu : tout tient, sans barre de défilement ----------
for (const [largeur, hauteur, nombre] of [[1000, 820, 6], [1000, 560, 6], [1300, 640, 12], [1920, 1000, 6]]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: hauteur } });
  // Un PC qui crée des serveurs, comme à la visite d'avant.
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, sait: ["creer"], serveurs: [], etat: null };
  if (hauteur === 820) pc.ouvert = false;   // Cloudex s'ouvre : d'abord dit fermé
  await c.addInitScript((m) => { if (!localStorage.getItem("cloudex-peut-creer")) localStorage.setItem("cloudex-peut-creer", m); }, JSON.stringify({ pcs: [pc.pc], montre: true }));
  await c.routeWebSocket("**/api/canal", () => {});
  const liste = [{ id: "survie", nom: "Survie des potes du lycée" }, ...Array.from({ length: nombre - 1 }, (_, i) => ({ id: "s" + i, nom: "Serveur " + i }))].map((x, i) => ({ ...x, jeu: "minecraft", majMonde: 1e12 - i, hebergeur: null }));
  await c.route("**/*", (r) => {
    const u = new URL(r.request().url());
    if (u.origin !== B) return r.abort();
    if (u.pathname === "/api/compte") return r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: liste.map((x) => x.id), pcs: [pc] } });
    if (u.pathname === "/api/mes-serveurs") return r.fulfill({ json: { maintenant: 1e12, serveurs: liste } });
    if (u.pathname === "/api/icone-serveur") return r.fulfill({ status: 404 });   // monde sans logo
    return r.continue();
  });
  const p = suivre(await c.newPage()), erreurs = [];
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.goto(B + "/survie");
  await p.locator(".pl-bas .ms-ligne").first().waitFor({ state: "attached" });
  await attendre(p);
  const r = await p.evaluate(() => { const m = document.querySelector(".pl-menu"), l = document.querySelector(".pl-bas .ms-lignes");
    return { menu: m.scrollHeight - m.clientHeight, liste: l.scrollHeight - l.clientHeight, vus: [...l.children].filter((x) => x.offsetHeight).length, bouton: document.querySelector(".pl-voir")?.innerText.trim() || "" }; });
  const attendu = largeur < 1181 ? r.vus === 0 && r.bouton === "Survie des potes du lycée" : nombre === 12 ? r.vus > 0 && r.vus < 12 && r.bouton === "Voir les 12" : r.vus === 6 && !r.bouton;
  verifie("mes serveurs, " + largeur + " × " + hauteur + ", " + nombre + " serveurs : rien ne défile dans le menu", !erreurs.length && r.menu <= 0 && r.liste <= 0 && attendu, { ...r, erreurs });
  const entier = () => p.evaluate(() => ["#geNouveau", ".pl-compte"].every((s) => { const x = document.querySelector(s), b = x && x.getBoundingClientRect(); return b && b.height > 0 && b.bottom <= innerHeight && x.contains(document.elementFromPoint(b.x + b.width / 2, b.y + b.height / 2)); }));
  verifie("mes serveurs, " + largeur + " × " + hauteur + " : « Nouveau serveur » et le compte se voient sans rien ouvrir", await entier(), null);
  if (r.bouton) {
    await p.locator(".pl-voir").click(); await attendre(p);
    const sansRepli = await p.evaluate(() => [...document.querySelectorAll(".pl-tous img, .pl-voir img")].filter((i) => i.offsetHeight && !i.src.endsWith("Grass_Block")).length);
    verifie("mes serveurs, " + largeur + " × " + hauteur + " : un monde sans logo montre le bloc d'herbe", sansRepli === 0, sansRepli);
    await p.keyboard.press("Escape");
    await p.evaluate(() => { for (let i = 0; i < 3; i++) document.querySelector(".pl-pages").append(document.querySelector(".pl-pages button").cloneNode(true)); }); await attendre(p);
    verifie("mes serveurs, " + largeur + " × " + hauteur + " : trois pages de plus, tout tient encore", await p.evaluate(() => { const m = document.querySelector(".pl-menu"); return m.scrollHeight <= m.clientHeight; }), null);
    await p.locator(".pl-voir").click();
    const tous = await p.locator(".pl-tous .ms-ligne:visible").count();
    await p.locator(".pl-tous .ms-ligne").nth(1).click(); await attendre(p);
    verifie("mes serveurs, " + largeur + " × " + hauteur + " : au clic, tous les autres, et on y va", tous === nombre && new URL(p.url()).pathname === "/s0", { tous, url: p.url() });
  }
  await capture(p, "mes-serveurs-" + largeur);
  await c.close();
}

// ---------- menu du bas au téléphone : les noms ne se touchent pas, chaque page reste à portée ----------
if (tour()) {
  const c = await contexteNeuf({ viewport: { width: 360, height: 740 }, isMobile: true, hasTouch: true });
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, sait: ["joueursLire", "reglagesLire", "sauvegardesLire", "modsLire"], serveurs: ["survie"], etat: null };
  await c.routeWebSocket("**/api/canal", () => {});
  await c.route("**/*", (r) => {
    const u = new URL(r.request().url());
    if (u.origin !== B) return r.abort();
    return u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [pc] } }) : r.continue();
  });
  const p = suivre(await c.newPage());
  await p.goto(B + "/survie"); await p.locator(".pl-pages > button").first().waitFor(); await attendre(p);
  const r = await p.evaluate(() => {
    const noms = [...document.querySelectorAll(".pl-pages > button")].map((b) => { const g = document.createRange(); g.selectNodeContents(b.lastChild); const x = g.getBoundingClientRect(); return [x.left, x.right]; });
    return { pages: document.querySelectorAll(".pl-pages button:not(.pl-plus)").length, ecart: Math.min(...noms.slice(1).map((x, i) => x[0] - noms[i][1])) };
  });
  verifie("menu au téléphone : au moins 10 px entre deux noms", r.pages > 5 && r.ecart >= 10, r);
  await p.locator(".pl-plus").click(); await p.locator(".pl-suite button", { hasText: "Utilitaire" }).click();
  verifie("menu au téléphone : « Plus » ouvre une page et se referme", await p.evaluate(() => document.documentElement.dataset.vue === "utilitaire" && document.querySelector(".pl-plus").hasAttribute("aria-current") && !document.querySelector(".pl-suite").matches(":popover-open")), null);
  await p.locator(".pl-plus").click(); await p.touchscreen.tap(60, 300); await attendre(p);
  verifie("menu au téléphone : toucher l'Utilitaire ferme « Plus »", !(await p.locator(".pl-suite").isVisible()), null);
  await c.close();
}

// ---------- inviter, Cloudex fermé partout : le site donne le lien, ou dit pourquoi pas ----------
for (const largeur of [1300, 390]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: 860 } });
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: false, sait: ["inviter", "lienChanger"], serveurs: ["survie"], etat: null }, demandes = [];
  let reponse = { ok: false, erreur: "droit" };
  let lien = null;
  await c.routeWebSocket("**/api/canal", (w) => { lien = w; w.onMessage((m) => { if (m === "ping") return; const o = JSON.parse(m); if (o.t === "ordre") { demandes.push("pc"); w.send(JSON.stringify({ t: "reponse", n: o.n, ok: false, erreur: "ferme" })); } }); });
  await c.route("**/*", (r) => {
    const u = new URL(r.request().url());
    if (u.origin !== B) return r.abort();
    if (u.pathname === "/api/compte/invitation") { demandes.push(r.request().postDataJSON().id); return r.fulfill({ status: reponse.ok ? 200 : 409, json: reponse }); }
    return u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [pc] } }) : r.continue();
  });
  const p = suivre(await c.newPage()), f = p.locator("dialog[open]");
  await p.goto(B + "/survie");
  await p.locator("#poInviter").click(); await f.waitFor();
  const refus = await f.innerText();
  await f.locator("button", { hasText: "Fermer" }).click();
  reponse = { ok: true, code: "ABCD-EFGH-JKMN", motDePasse: null };
  await p.locator("#poInviter").click(); await f.waitFor(); await attendre(p);
  const donne = await f.innerText();
  await capture(p, "inviter-ferme-" + largeur);
  verifie("inviter, Cloudex fermé, " + largeur + " px : le lien s'affiche, ou la permission manquante", /pas la permission d’inviter/.test(refus) && donne.includes("/survie#invite/ABCD-EFGH-JKMN") && !donne.includes("Changer le lien") && demandes.join() === "survie,survie", { refus, donne, demandes });
  // Coupé net : encore dit ouvert, il ne répond plus.
  await f.locator("button", { hasText: "Fermer" }).click();
  lien.send(JSON.stringify({ t: "pcs", pcs: [{ ...pc, ouvert: true }] })); demandes.length = 0; await attendre(p);
  await p.locator("#poInviter").click(); await f.waitFor();
  verifie("inviter, PC coupé net, " + largeur + " px : le site prend le relais", (await f.innerText()).includes("#invite/ABCD-EFGH-JKMN") && demandes.join() === "pc,survie", demandes);
  // Aucun PC de ce compte ne s'est relié : Cloudex s'ouvre sans fenêtre, et le lien s'affiche dans cette page.
  await f.locator("button", { hasText: "Fermer" }).click();
  lien.send(JSON.stringify({ t: "pcs", pcs: [pc] })); reponse = { ok: false, erreur: "inconnu" }; await attendre(p);
  const voulu = () => p.evaluate(() => localStorage.getItem("cloudex-heberger")), appels = [], cdp = await c.newCDPSession(p);
  await cdp.send("Page.enable"); cdp.on("Page.frameRequestedNavigation", (e) => appels.push(e.url));
  await p.locator("#poInviter").click(); await f.locator("li", { hasText: "Cloudex s’ouvre" }).waitFor();
  const rouvre = await f.locator("li", { hasText: "La page se rouvre" }).count(), garde = await voulu();
  reponse = { ok: true, code: "ABCD-EFGH-JKMN", motDePasse: null }; lien.send(JSON.stringify({ t: "pcs", pcs: [{ ...pc, sait: [], ouvert: true, etat: { mode: "libre", serveur: { id: "survie", nom: "Survie" } } }] }));
  await f.locator("text=#invite/").waitFor();
  const oublie = !(await voulu());
  verifie("inviter, compte sans PC relié, " + largeur + " px : Cloudex ouvert, le lien s'affiche dans la même page", !rouvre && oublie && appels.filter((x) => x.startsWith("cloudex:")).map((x) => x.split("@")[0]).join() === "cloudex://fond/survie", { rouvre, oublie, appels });
  // Vraiment un autre compte : Cloudex rouvre la page, elle montre le lien. Une seule fois.
  appels.length = 0;
  await p.evaluate((v) => addEventListener("pagehide", () => localStorage.setItem("cloudex-heberger", v)), garde);
  reponse = { ok: true, code: "ABCD-EFGH-JKMN", motDePasse: null }; await p.goto(B + "/survie"); await f.waitFor();
  const affiche = await f.innerText(), reste = await voulu();
  await p.evaluate((v) => addEventListener("pagehide", () => localStorage.setItem("cloudex-heberger", v)), garde);
  reponse = { ok: false, erreur: "inconnu" }; await p.goto(B + "/survie"); await p.locator("text=reconnecte-toi depuis Mon compte").waitFor();
  verifie("inviter, navigateur sur un autre compte, " + largeur + " px : la page rouverte montre le lien, sans rouvrir Cloudex en boucle", affiche.includes("#invite/ABCD-EFGH-JKMN") && !reste && !(await f.count()) && !appels.some((x) => x.startsWith("cloudex:")), { garde, affiche, reste, appels });
  await c.close();
}

// ---------- « Nouveau serveur » : là dès l'ouverture chez qui crée, jamais chez les autres ----------
for (const largeur of [1100, 390]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: 820 }, deviceScaleFactor: captures ? 2 : 1 });
  let compte = null, prise = null;   // « compte » retient la réponse de /api/compte ; « prise », le lien du PC, ne dit rien tout seul
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, sait: ["creer"], serveurs: [], etat: null };
  await c.route("**/*", async (r) => {
    const u = new URL(r.request().url());
    if (u.origin !== B) return r.abort();
    if (u.pathname !== "/api/compte") return r.continue();
    await compte;
    return r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: [], pcs: [pc] } }).catch(() => {});
  });
  await c.routeWebSocket("**/api/canal", (w) => { prise = w; });
  const p = suivre(await c.newPage()), erreurs = [], b = p.locator("#geNouveau");
  p.on("pageerror", (e) => erreurs.push(e.message));
  const la = () => b.isVisible(), ouvre = async () => { prise = null; await p.goto(B + "/"); };
  const repond = async (admin) => { await jusqua(() => prise); prise.send(JSON.stringify({ t: "pcs", pcs: [{ ...pc, etat: { gestion: { admin } } }] })); };
  await ouvre(); await attendre(p);
  const inconnu = await la();
  await repond(true); await b.waitFor({ timeout: 5000 }).catch(() => {});
  const apres = await la();
  let lacher; compte = new Promise((f) => { lacher = f; });
  await ouvre();
  const tout = await la();   // ni /api/compte ni le PC n'ont répondu
  await capture(p, "nouveau-serveur-" + largeur);
  if (tout) await b.click();
  const attente = await p.locator(".ge-feuille .po-reveil").isVisible();
  lacher(); compte = null; await repond(true);
  // D'abord la question, rien de choisi d'avance ; le formulaire suit le clic.
  const choix = p.locator(".ge-trois button"), question = await choix.last().waitFor({ timeout: 5000 }).then(() => p.locator(".ge-feuille input").count(), () => 1);
  if (!question) await choix.last().click();
  const formulaire = !question && await p.locator(".ge-feuille input").first().waitFor({ timeout: 5000 }).then(() => true, () => false);
  verifie("nouveau serveur, " + largeur + " px : là dès l'ouverture, et le clic attend le PC, puis demande quel serveur", !erreurs.length && !inconnu && apres && tout && attente && formulaire, { inconnu, apres, tout, attente, formulaire, erreurs });
  await ouvre(); await repond(false); await b.waitFor({ state: "hidden", timeout: 5000 }).catch(() => {});
  const retire = !(await la());
  await ouvre();
  verifie("nouveau serveur, " + largeur + " px : jamais chez qui ne crée pas", retire && !(await la()), { retire });
  await attendre(p);
  const t = await p.evaluate(() => { const r = (s) => document.querySelector(s).getBoundingClientRect(), m = r(".marque"), x = r(".pl-moi"); return { ecart: Math.abs(m.top + m.height / 2 - x.top - x.height / 2), droite: innerWidth - x.right, deborde: document.documentElement.scrollWidth - innerWidth }; });
  verifie("accueil, " + largeur + " px : la tête du compte à hauteur du logo", t.ecart < 12 && t.deborde <= 0, t);
  await capture(p, "accueil-compte-" + largeur);
  await c.close();
}

// ---------- Cloudex fermé : le clic l'ouvre et la suite arrive seule ; une page rechargée ne le rouvre pas ----------
for (const quoi of ["Réglages", "Mon compte", "Nouveau serveur", "Se connecter"]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: 1300, height: 860 }, deviceScaleFactor: captures ? 2 : 1 }), visiteur = quoi === "Se connecter";
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: false, sait: ["creer", "pseudo", "reglagesLire", "sauvegardesLire"], serveurs: ["survie"], etat: null };
  let prise = null; const appels = [];
  await c.routeWebSocket("**/api/canal", (w) => { prise = w; w.onMessage((brut) => {
    if (brut[0] !== "{") return;
    const m = JSON.parse(brut); if (m.t === "ordre") w.send(JSON.stringify({ t: "reponse", n: m.n, pc: m.pc, ok: true, domaines: ["exemple.fr"], ids: [], versions: ["26.2"], bedrock: true, arretVide: true, enDirect: true, redemarrage: [], valeurs: { difficulte: "normal", mode: "survival", sommeil: 100, joueursMax: 20 } }));
  }); });
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: visiteur ? { relie: false } : { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [pc] } }) : r.continue(); });
  await c.addInitScript((id) => localStorage.setItem("cloudex-peut-creer", JSON.stringify({ pcs: [id], montre: false })), pc.pc);
  // Les « evaluate » de Playwright comptent comme un clic pour le navigateur : seuls les vrais clics comptent ici.
  await c.addInitScript(() => { let clic = -1e9; addEventListener("pointerdown", () => { clic = performance.now(); }, true); Object.defineProperty(navigator, "userActivation", { value: { get isActive() { return performance.now() - clic < 5000; } } }); });
  const p = suivre(await c.newPage()), erreurs = [], cdp = await c.newCDPSession(p);
  p.on("pageerror", (e) => erreurs.push(e.message));
  await cdp.send("Page.enable"); cdp.on("Page.frameRequestedNavigation", (e) => { if (e.url.startsWith("cloudex:")) appels.push(e.url.split(/[@?]/)[0]); });
  await p.clock.install();
  await p.goto(B + "/survie" + (quoi === "Réglages" ? "#/reglages" : "")); await attendre(p);
  if (visiteur) {
    await p.locator(".pl-entrer").click(); await p.locator("dialog[open] .po-etapes").waitFor(); await jusqua(() => appels.length);
    const avant = await p.locator("dialog[open] input").count();
    await p.clock.runFor(27000); await p.locator("dialog[open] input").waitFor();
    await attendre(p); await capture(p, "reveil-muet-connecter");
    verifie("se connecter : Cloudex s'ouvre tout de suite, la phrase seulement s'il ne répond pas", !erreurs.length && !avant && appels.join() === "cloudex://relier/survie", { avant, appels, erreurs });
    await c.close(); continue;
  }
  const seul = appels.length, bouton = quoi !== "Réglages" || await p.locator(".po-reveil button", { hasText: "Ouvrir Cloudex" }).isVisible();
  if (quoi === "Réglages") { await p.locator(".pl-pages button", { hasText: "Sauvegardes" }).click(); await p.locator(".po-reveil", { hasText: "s’ouvre" }).waitFor(); await p.locator(".pl-pages button", { hasText: quoi }).click(); }
  else await p.locator(quoi === "Mon compte" ? ".pl-compte" : "#geNouveau").click();
  await p.locator(".po-reveil", { hasText: "s’ouvre" }).waitFor(); await jusqua(() => appels.length); await attendre(p);
  await capture(p, "reveil-ouvre-" + quoi);
  await p.clock.runFor(27000); await p.locator(".po-reveil button", { hasText: "Réessayer" }).waitFor();
  await attendre(p); await capture(p, "reveil-muet-" + quoi);
  prise.send(JSON.stringify({ t: "pcs", pcs: [{ ...pc, ouvert: true, etat: { mode: "libre", serveur: { id: "survie", nom: "Survie" }, gestion: { admin: true, peutCreer: true } } }] }));
  await p.clock.runFor(1000);
  const suite = await p.locator({ "Réglages": ".ge button >> text=Réglages par défaut", "Mon compte": "dialog[open] .po-lignes button >> text=Pseudo", "Nouveau serveur": ".ge-trois button" }[quoi]).first().waitFor({ timeout: 10000 }).then(() => true, () => false);
  await attendre(p); await capture(p, "reveil-suite-" + quoi);
  verifie(quoi + ", Cloudex fermé : le clic l'ouvre une fois, puis la page se remplit", !erreurs.length && !seul && bouton && suite && !(await p.locator(".po-reveil").count()) && appels.join() === "cloudex://fond/survie", { seul, bouton, suite, appels, erreurs });
  await c.close();
}

// ---------- joueurs, serveur éteint : la liste est là même Cloudex fermé, et tout s'y change sauf expulser ----------
for (const [id, largeur] of [["survie", 1280], ["survie", 390], ["pal", 1280]]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: 860 }, deviceScaleFactor: captures ? 2 : 1, isMobile: largeur < 500, hasTouch: largeur < 500 }), recus = [], erreurs = [];
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: false, sait: ["joueursLire", "joueurGerer"], serveurs: [id], etat: null };
  const libre = (monde, plus) => ({ mode: "libre", etat: "arrete", pseudo: "Tom", serveur: { id, nom: "Survie" }, gestion: { joueursEteint: true, majMonde: monde }, ...plus });
  let prise = null, hote = null, liste = id === "pal" ? [{ id: "steam_1", nom: "Griffeur", banni: true }] : [{ id: uuid(1), nom: "Tom", op: true }, { id: uuid(2), nom: "Kenzo" }, { id: uuid(9), nom: "Griffeur", banni: true, motif: "Triche" }];
  const dire = (x) => prise.send(JSON.stringify({ t: "pcs", pcs: [{ ...pc, ...x }] }));
  await c.routeWebSocket("**/api/canal", (w) => { prise = w; w.onMessage((brut) => {
    if (brut[0] !== "{") return;
    const m = JSON.parse(brut); if (m.t !== "ordre") return;
    recus.push(m.nom + (m.action ? " " + m.action + " " + m.joueur : ""));
    if (m.action === "bannir") {   // la place est prise un instant : ce PC passe pour l'hôte
      hote = { pseudo: "Tom", etat: "reglages", depuis: Date.now() };
      dire({ ouvert: true, etat: libre(1, { mode: "moi", etat: "synchro", reglages: true }) });
      liste = liste.map((j) => (j.id === m.joueurId ? { ...j, banni: true, motif: m.motif } : j));
    } else if (m.action === "debannir") liste = liste.filter((j) => j.id !== m.joueurId);
    if (m.action) return void setTimeout(() => { w.send(JSON.stringify({ t: "reponse", n: m.n, pc: m.pc, ok: true, liste })); dire({ ouvert: true, etat: libre(2) }); }, m.action === "bannir" ? 4500 : 400);
    w.send(JSON.stringify({ t: "reponse", n: m.n, pc: m.pc, ok: true, liste }));
  }); });
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: [id], pcs: [pc] } }) : r.continue(); });
  await c.route(B + "/api/serveur?**", async (r) => { const rep = await r.fetch(); return r.fulfill({ response: rep, json: { ...await rep.json(), hebergeur: hote } }); });
  const p = suivre(await c.newPage()), jo = p.locator(".jo");
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.goto(B + "/" + id + "#/joueurs"); await jo.locator("li").first().waitFor(); await jusqua(() => prise); await attendre(p);
  const ferme = await jo.evaluate((x) => ({ noms: x.querySelectorAll("li").length, gestes: x.querySelectorAll("li button, li input").length, reveil: x.querySelectorAll(".po-reveil").length, inviter: x.querySelectorAll("section .po-inviter").length }));
  await capture(p, "joueurs-ferme-" + id + "-" + largeur);
  dire({ ouvert: true, etat: libre(1) });
  const bannis = jo.locator("section", { hasText: "Bannis" });
  await bannis.waitFor(); await attendre(p);
  const lu = await jo.evaluate((x) => ({ expulser: /Expulser/.test(x.innerText), reveil: x.querySelectorAll(".po-reveil").length, inviter: x.querySelectorAll("section .po-inviter").length, deborde: document.documentElement.scrollWidth - innerWidth }));
  await capture(p, "joueurs-eteint-" + id + "-" + largeur);
  let pendant = true;
  if (id === "survie") {
    const kenzo = jo.locator("li", { hasText: "Kenzo" });
    if (largeur < 500) { await kenzo.locator(".jo-gerer").click(); await p.locator("dialog[open] button", { hasText: "Bannir" }).click(); } else await kenzo.locator("button", { hasText: "Bannir" }).click();
    await p.locator("dialog[open] input").fill("Pause"); await p.locator("dialog[open] .danger").click();
    await kenzo.locator(".ge-roue").first().waitFor({ state: "attached" }); pendant = await jo.locator("li").count() > 2;
    await jo.evaluate((x) => { window.vus = []; new MutationObserver(() => window.vus.push(...[...x.querySelectorAll(".jo-avis")].map((a) => a.innerText))).observe(x, { childList: true, subtree: true }); });
    await bannis.locator("li", { hasText: "Kenzo" }).waitFor();
    // Le site croit encore ce PC hôte jusqu'à sa prochaine lecture : la liste ne doit pas s'effacer.
    pendant = pendant && !(await p.evaluate(() => window.vus.length)); hote = null;
  }
  await bannis.locator("li", { hasText: "Griffeur" }).locator("button:visible", { hasText: "Débannir" }).click();
  await bannis.locator("li", { hasText: "Griffeur" }).waitFor({ state: "detached" });
  verifie("joueurs, serveur éteint, /" + id + ", " + largeur + " px : la liste même Cloudex fermé, puis bannir et débannir", !erreurs.length && ferme.noms > 0 && !ferme.gestes && ferme.reveil === 1 && ferme.inviter === 1 && !lu.expulser && !lu.reveil && lu.inviter === 1 && lu.deborde <= 0 && pendant
    && recus.filter((x) => x.includes(" ")).join() === (id === "pal" ? "" : "joueurGerer bannir Kenzo,") + "joueurGerer debannir Griffeur", { ferme, lu, pendant, recus, erreurs });
  await c.close();
}

// ---------- joueurs, vu par l'admin : le jeu et les permissions du compte dans la même fiche ----------
for (const largeur of [1280, 390]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: 860 }, deviceScaleFactor: captures ? 2 : 1, isMobile: largeur < 500, hasTouch: largeur < 500 }), recus = [], erreurs = [];
  const CLES = ["heberger", "reglages", "sauvegardes", "joueurs", "console", "mods", "inviter"], tous = { heberger: true, ia: false };
  // Deux comptes ont pris le pseudo de Kenzo ; Yanis n'est jamais venu en jeu ; Mae (page publique) n'a pas de compte.
  const gens = [["a", "Tom", true], ["b", "Lina"], ["c", "Kenzo"], ["d", "kenzo"], ["e", "Yanis"]].map(([qui, pseudo, admin]) => ({ qui, pseudo, admin: !!admin, moi: qui === "a", vu: Date.now(), plus: {} }));
  const vue = () => ({ tous, gens: gens.map(({ plus, ...g }) => ({ ...g, propres: Object.keys(plus), droits: Object.fromEntries(CLES.map((k) => [k, g.admin || (plus[k] ?? !!tous[k])])) })) });
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, sait: ["joueursLire", "joueurGerer", "droitsLire", "droitsChanger"], serveurs: ["survie"],
    etat: { mode: "libre", etat: "arrete", pseudo: "Tom", serveur: { id: "survie", nom: "Survie" }, gestion: { admin: true, joueursEteint: true, majMonde: 1 } } };
  await c.routeWebSocket("**/api/canal", (w) => { w.onMessage((brut) => {
    if (brut[0] !== "{") return;
    const m = JSON.parse(brut); if (m.t !== "ordre") return;
    if (m.nom === "droitsChanger") { recus.push(m.qui + " " + JSON.stringify(m.droits)); Object.assign(gens.find((g) => g.qui === m.qui).plus, m.droits); }
    if (m.nom === "joueurGerer") recus.push(m.action + " " + m.joueur);
    w.send(JSON.stringify({ t: "reponse", n: m.n, pc: m.pc, ok: true, ...(/^droits/.test(m.nom) ? vue() : { liste: [{ id: uuid(1), nom: "Tom", op: true }, { id: uuid(2), nom: "Kenzo" }, { id: uuid(4), nom: "Lina", op: m.action === "operateur" }] }) }));
  }); setTimeout(() => w.send(JSON.stringify({ t: "pcs", pcs: [pc] })), 50); });
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [pc] } }) : r.continue(); });
  await c.route(B + "/api/serveur?**", async (r) => { const rep = await r.fetch(); return r.fulfill({ response: rep, json: { ...await rep.json(), hebergeur: null } }); });
  const p = suivre(await c.newPage()), ligne = (nom) => p.locator(".jo-ouvre", { hasText: nom }).first(), fiche = p.locator("dialog[open]"), inter = (nom) => fiche.locator(".ge-inter", { hasText: nom }).first();
  const fermee = async () => { await fiche.locator(".pl-fin button", { hasText: "Fermer" }).click(); await fiche.waitFor({ state: "detached" }); };
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.goto(B + "/survie#/joueurs"); await p.locator(".jo-ouvre .ge-droits").first().waitFor(); await attendre(p);
  await capture(p, "joueurs-admin-" + largeur);
  await ligne("Lina").click(); await inter("Utiliser la console").click(); await fiche.locator("button", { hasText: "Comme tout le monde" }).waitFor();
  await inter("Opérateur").click(); await jusqua(() => recus.some((x) => x.startsWith("operateur")));
  const lina = await fiche.count() === 1 && await inter("Gérer les joueurs").locator("input").isChecked(); await capture(p, "joueurs-admin-fiche-" + largeur); await fermee();
  await ligne("Kenzo").click(); const choix = await fiche.locator(".jo-choix button").count(), avant = await fiche.locator(".ge-regler").count(); await fermee();
  await ligne("Mae").click(); const mae = [await fiche.locator(".ge-regler").count(), /pas encore ouvert Cloudex/.test(await fiche.innerText())]; await fermee();
  const jamais = await p.locator(".jo section", { hasText: "Pas encore vus en jeu" }).locator("li").allInnerTexts(), deborde = await p.evaluate(() => document.documentElement.scrollWidth - innerWidth);
  verifie("joueurs, vu par l'admin, " + largeur + " px : jeu et permissions dans la même fiche, deux comptes du même pseudo jamais confondus", !erreurs.length && lina && choix === 2 && avant === 0 && mae[0] === 0 && mae[1] && jamais.length === 1 && /Yanis/.test(jamais[0]) && deborde <= 0
    && recus.join() === 'b {"console":true,"joueurs":true},operateur Lina', { lina, choix, avant, mae, jamais, deborde, recus, erreurs });
  await c.close();
}

// PC occupé, puis relancé par sa mise à jour : « Héberger » repart tout seul quand il revient.
if (tour()) {
  const c = await contexteNeuf({ viewport: { width: 1300, height: 860 } }), recus = [];
  const libre = { mode: "libre", serveur: { id: "survie", nom: "Survie" } };
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, sait: ["heberger"], serveurs: ["survie"], etat: libre };
  let prise = null; const dire = (x) => prise.send(JSON.stringify({ t: "pcs", pcs: [{ ...pc, ...x }] }));
  await c.routeWebSocket("**/api/canal", (w) => { prise = w; w.onMessage((brut) => {
    if (brut[0] !== "{") return;
    const m = JSON.parse(brut); if (m.nom !== "heberger") return;
    recus.push(m.n); w.send(JSON.stringify({ t: "reponse", n: m.n, pc: m.pc, ...(recus.length === 1 ? { ok: false, erreur: "attend", texte: "Cloudex se met à jour sur ce PC…" } : { ok: true }) }));
  }); });
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [pc] } }) : r.continue(); });
  await c.route(B + "/api/serveur?**", async (r) => { const rep = await r.fetch(); return r.fulfill({ response: rep, json: { ...await rep.json(), hebergeur: null } }); });
  const p = suivre(await c.newPage());
  await p.clock.install(); await p.goto(B + "/survie"); await jusqua(() => prise); dire({}); await attendre(p);   // sa réponse redessine les boutons : un clic au même instant se perdrait
  await clicHeberger(p); await p.clock.runFor(1000); await p.locator(".pl-mot", { hasText: "se met à jour" }).waitFor();
  dire({ etat: { ...libre, maj: true } }); await p.clock.runFor(6000); dire({ ouvert: false, etat: null, parti: "maj", vu: Date.now() + 6000 }); await p.clock.runFor(6000);
  const pendant = recus.length;
  dire({ etat: libre }); await p.clock.runFor(3000); await jusqua(() => recus.length > 1);
  verifie("Héberger pendant une mise à jour : l'ordre attend, puis repart une seule fois", pendant === 1 && recus.length === 2 && !(await p.locator("dialog[open]").count()), { pendant, recus: recus.length });
  await c.close();
}

// Rien à ouvrir depuis un téléphone. Un autre PC déjà ouvert : l'ouvrir de nouveau ne donnerait pas celui qui crée.
for (const mobile of [true, false]) {
  if (!tour()) continue;
  const c = await contexteNeuf(mobile ? { viewport: { width: 390, height: 860 }, isMobile: true, hasTouch: true } : { viewport: { width: 1300, height: 860 } }), appels = [];
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: false, sait: ["creer", "sauvegardesLire", "codeAjouter"], serveurs: ["survie"], etat: null };
  const autre = { ...pc, pc: "b".repeat(16), ouvert: true, etat: { mode: "libre", gestion: { admin: false } } };
  await c.routeWebSocket("**/api/canal", () => {});
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: mobile ? [pc] : [pc, autre] } }) : r.continue(); });
  await c.addInitScript((id) => localStorage.setItem("cloudex-peut-creer", JSON.stringify({ pcs: [id], montre: false })), pc.pc);
  const p = suivre(await c.newPage()), cdp = await c.newCDPSession(p);
  await cdp.send("Page.enable"); cdp.on("Page.frameRequestedNavigation", (e) => { if (e.url.startsWith("cloudex:")) appels.push(e.url); });
  await p.goto(B + "/survie"); await p.locator(".pl-pages > button").first().waitFor(); await attendre(p);
  if (mobile) {
    await p.locator(".pl-pages > button, .pl-suite button", { hasText: "Sauvegardes" }).first().click(); await p.locator(".po-reveil").waitFor(); await attendre(p);
    const dit = await p.locator(".po-reveil").innerText();
    verifie("Cloudex fermé, au téléphone : la page le dit et n'ouvre rien", !appels.length && /fermé sur PC/.test(dit) && !(await p.locator(".po-reveil button").count()), { dit, appels });
  } else { const mot = await p.locator("#geNouveau").innerText(); verifie("Cloudex ouvert sur un PC qui ne crée pas : « Ajouter un serveur »", mot === "Ajouter un serveur", mot); }
  await c.close();
}

// ---------- « Réparer » : une perte n'est jamais acceptée sans le second clic, et l'accord rendu est celui du bilan affiché ----------
if (tour()) {
  const c = await contexteNeuf({ viewport: { width: 1100, height: 820 }, deviceScaleFactor: captures ? 2 : 1 });
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, sait: ["heberger", "reparer"], serveurs: ["survie"], etat: { mode: "libre", serveur: { id: "survie", nom: "Survie" }, reparation: { manques: 2, enCours: false } } };
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [pc] } }) : r.continue(); });
  const ordres = [];
  let dit; const canalDit = new Promise((vu) => { dit = vu; });   // sa réponse redessine les boutons : un clic au même instant se perdrait
  await c.routeWebSocket("**/api/canal", (w) => {
    setTimeout(() => { w.send(JSON.stringify({ t: "pcs", pcs: [pc] })); dit(); }, 100);
    w.onMessage((brut) => {
      if (brut === "ping") return;
      const m = JSON.parse(brut); if (m.nom !== "reparer") return;
      ordres.push(m.accord === undefined ? null : m.accord);
      // Le bilan change entre les deux clics : un nouveau bilan, un nouvel accord.
      const bilan = { exacts: 1, reculs: [], perdus: [{ sorte: "zone", dimension: "the_nether", x: -512, z: 0 }], monde: null };
      w.send(JSON.stringify({ t: "reponse", n: m.n, pc: m.pc, ok: true, bilan, ...(m.accord === "accord-2" ? { fait: true } : { aConfirmer: true, accord: "accord-" + ordres.length }) }));
    });
  });
  const p = suivre(await c.newPage()), erreurs = [], b = p.locator(".ap-bandeau button", { hasText: "Réparer" }), f = p.locator("dialog[open]");
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.goto(B + "/survie"); await b.waitFor(); await canalDit; await attendre(p);
  await b.click(); await f.waitFor(); await attendre(p);
  const avant = [...ordres];
  await capture(p, "reparer-bilan");
  await f.locator("button", { hasText: "Annuler" }).click(); await attendre(p);
  const annule = [...ordres];
  ordres.length = 0;
  await b.click(); await f.waitFor();
  await f.locator("button", { hasText: "Réparer quand même" }).click(); await f.waitFor(); await attendre(p);
  const change = [...ordres];
  await f.locator("button", { hasText: "Réparer quand même" }).click(); await p.locator(".pl-mot").waitFor();
  verifie("réparer : rien n'est accepté sans le second clic", !erreurs.length && avant.join() === "" && avant.length === 1 && annule.length === 1, { avant, annule, erreurs });
  verifie("réparer : l'accord rendu est celui du bilan affiché, même s'il a changé", change.length === 2 && ordres.length === 3 && ordres[0] === null && ordres[1] === "accord-1" && ordres[2] === "accord-2" && /Monde réparé\.$/.test(await p.locator(".pl-mot").innerText()), ordres);
  await c.close();
}

// ---------- place prise sur le PC et retours en arrière : rien ne s'efface pour de bon sans le dire d'abord ----------
for (const [largeur, jeu] of [[1100, "minecraft"], [390, "minecraft"], [1100, "palworld"]]) {
  if (!tour()) continue;
  const id = jeu === "palworld" ? "palpagos" : "survie", c = await contexteNeuf({ viewport: { width: largeur, height: 860 }, deviceScaleFactor: captures ? 2 : 1, isMobile: largeur < 500, hasTouch: largeur < 500 });
  const pc = { pc: "a".repeat(16), nom: "PC de Tom", pseudo: "Tom", pseudoPalworld: "Tom", version: "1", ouvert: true, sait: ["pseudo", "placeLire", "placeLiberer", "stockageLire", "reglagesLire", "reglagesChanger", "retours", "arretVide", "sauvegardesLire"], serveurs: [id],
    etat: { mode: "libre", serveur: { id, nom: "Survie Lagon", jeu }, gestion: { admin: true, majMonde: 1 } } };
  let ici = [{ id: "survie", nom: "Survie Lagon", jeu: "minecraft", connu: true, monde: 4.4e9, sauvegardes: 1.7e9, misesDeCote: 2 }, { id: "palpagos", nom: "Palpagos", jeu: "palworld", connu: true, monde: 9e8, sauvegardes: 0, misesDeCote: 0 },
    { id: "vieux", nom: "vieux", jeu: null, connu: false, monde: 3e8, sauvegardes: 0, misesDeCote: 0 }, { id: "cache:", nom: "Cache", connu: true, monde: 1.2e9 }], retours = 1;
  const place = () => ({ disque: { disque: "C:", total: 953e9, libre: 442e9, mondes: 5.6e9, sauvegardes: 1.7e9, cache: 1.2e9 }, ici });
  const REPONSES = {
    placeLire: place, placeLiberer: (m) => { ici = ici.filter((s) => s.id !== m.place); return place(); },
    stockageLire: () => ({ cloudflare: { mondes: 3.4e9, envois: 312000, lectures: 1400000, appels: 18400 }, serveurs: { jours: 1, serveurs: [{ id: "survie", nom: "Survie Lagon", monde: 2.8e9, retours, versions: { 0: 1e8, 1: 4e8 } }, { id: "palpagos", nom: "Palpagos", monde: 2e8, retours: 0, versions: { 0: 1e7 } }] } }),
    reglagesLire: () => ({ arretVide: true, retours, bedrock: true, enDirect: true, redemarrage: [], valeurs: jeu === "minecraft" ? { difficulte: "normal", mode: "survival", sommeil: 100, joueursMax: 20, distanceVue: 10, distanceSimulation: 8, pvp: true, verifComptes: true } : {} }),
    retours: (m) => { retours = m.retours; return {}; }, sauvegardesLire: () => ({ liste: [], cloudMuet: false, retours }),
  };
  const envois = [];
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: [id], pcs: [pc] } }) : r.continue(); });
  await c.routeWebSocket("**/api/canal", (w) => {
    setTimeout(() => w.send(JSON.stringify({ t: "pcs", pcs: [pc] })), 100);
    w.onMessage((brut) => { if (brut === "ping") return; const m = JSON.parse(brut); if (!REPONSES[m.nom]) return; if (/^(placeLiberer|retours)$/.test(m.nom)) envois.push([m.nom, m.place ?? m.retours, m.malgre]); w.send(JSON.stringify({ t: "reponse", n: m.n, pc: m.pc, ok: true, ...REPONSES[m.nom](m) })); });
  });
  const p = suivre(await c.newPage()), erreurs = [], f = p.locator("dialog[open]"), ou = jeu + ", " + largeur + " px";
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.goto(B + "/" + id); await p.locator(".pl-pages > button").first().waitFor(); await attendre(p);
  // Réglages : désactiver les retours.
  const page = (nom) => p.locator(".pl-pages button", { hasText: nom }).first().evaluate((b) => b.click());
  await page("Réglages");
  const champ = p.locator(".ge-choix", { hasText: "Retours en arrière" }).locator("select");
  await champ.waitFor(); await jusqua(() => champ.isEnabled()); await attendre(p);
  await capture(p, "retours-reglages-" + jeu + "-" + largeur);
  const depart = await champ.inputValue();
  await champ.selectOption("0"); await p.locator(".ge-barre button", { hasText: "Enregistrer" }).click(); await f.waitFor(); await attendre(p);
  await capture(p, "retours-confirmer-" + jeu + "-" + largeur);
  const avant = envois.length, dit = await f.innerText();
  await f.locator("button", { hasText: "Enregistrer quand même" }).click(); await jusqua(() => envois.length);
  verifie("retours en arrière, " + ou + " : désactivés après l'avoir dit", !erreurs.length && depart === "1" && !avant && /effacées pour de bon/.test(dit) && envois.join() === "retours,0,", { depart, avant, dit, envois, erreurs });
  await page("Sauvegardes"); await p.locator(".ge-note", { hasText: "désactivés" }).waitFor(); await attendre(p);
  await capture(p, "retours-sauvegardes-" + jeu + "-" + largeur);
  // Stockage.
  envois.length = 0;
  if (largeur < 500) { await p.goto(B + "/"); await p.locator(".pl-moi").waitFor(); await attendre(p); }   // au téléphone, le compte s'ouvre de l'accueil
  await p.locator(largeur < 500 ? ".pl-moi" : ".pl-compte").click(); await p.locator(".po-lignes button", { hasText: "Stockage" }).click();
  await p.locator(".po-ici li").first().waitFor(); await p.locator(".po-place").waitFor(); await attendre(p);
  await capture(p, "stockage-" + jeu + "-" + largeur);
  const vu = await p.evaluate(() => ({ lignes: document.querySelectorAll(".po-ici li").length, texte: document.querySelector(".po-large").innerText, deborde: document.querySelector(".po-large").scrollWidth - document.querySelector(".po-large").clientWidth }));
  const liberer = async (nom) => { await p.locator(".po-ici li", { hasText: nom }).locator("button").click(); const q = p.locator('dialog[aria-label^="Libérer"]'); await q.waitFor(); const t = await q.innerText(); await capture(p, "stockage-liberer-" + nom.slice(0, 4) + "-" + jeu + "-" + largeur); await q.locator("button", { hasText: "Libérer" }).click(); return t; };
  const inconnu = await liberer("vieux"); await p.locator(".po-ici li", { hasText: "vieux" }).waitFor({ state: "detached" });
  const seul = envois.join("|");
  await p.locator(".po-tout button").click(); const q = p.locator('dialog[aria-label^="Libérer"]'); await q.waitFor(); const tout = await q.innerText();
  const rien = envois.length === 1; await q.locator("button", { hasText: "Libérer" }).click(); await p.locator(".po-ici").waitFor({ state: "detached" });
  verifie("stockage, " + ou + " : tout se voit, et ce qui serait perdu est dit avant de partir", !erreurs.length && vu.lignes === 4 && vu.deborde <= 0 && !/undefined|null|NaN/.test(vu.texte) && /ne connaît plus/.test(inconnu) && seul === "placeLiberer,vieux,true" && /2 parties mises de côté/.test(tout) && rien && envois.slice(1).every((x) => x[2] === false) && envois.length === 4, { vu, inconnu, seul, tout, envois, erreurs });
  await c.close();
}

// ---------- passer d'un serveur à l'autre : rien ne bouge à l'écran, et le souvenir ne survit pas au compte ----------
// Le PC sait tout ce que l'appli annonce (lu dans son code) : un bouton ajouté pour un nouvel ordre est essayé aussi.
const SAIT = [...new Set(fs.readdirSync(depot + "/app/src").filter((n) => n.endsWith(".cs")).flatMap((n) => [...fs.readFileSync(depot + "/app/src/" + n, "utf8").matchAll(/ordres\["(\w+)"\] =/g)].map((m) => m[1])))];
for (const largeur of [1920, 1000, 390]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: 900 } });
  const liste = ["survie", "pvp", "palpagos"].map((id, i) => ({ id, nom: id, jeu: id === "palpagos" ? "palworld" : "minecraft", majMonde: 1e12 - i, hebergeur: null }));
  const pc = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", ouvert: true, sait: SAIT, serveurs: liste.map((x) => x.id), etat: null };
  let relie = true, retire = null;   // retire : serveur sorti du compte, toujours connecté
  const lent = (r, o) => setTimeout(() => r.fulfill({ json: o }).catch(() => {}), 300);
  await c.route("**/*", (r) => {
    const u = new URL(r.request().url());
    if (u.origin !== B) return r.abort();
    if (u.pathname === "/api/compte") return lent(r, relie ? { relie, pseudo: "Tom", serveurs: pc.serveurs.filter((x) => x !== retire), pcs: [{ ...pc, serveurs: pc.serveurs.filter((x) => x !== retire) }] } : { relie });
    if (u.pathname === "/api/mes-serveurs") return lent(r, { maintenant: 1e12, serveurs: relie ? liste : [] });
    if (u.pathname === "/api/adresses") return relie && r.request().postDataJSON().id !== retire ? lent(r, { ok: true, adresses: r.request().postDataJSON().id === "palpagos" ? { palworld: "pal.exemple.fr" } : { java: "a.exemple.fr", bedrock: "a.exemple.fr" } }) : lent(r, { ok: false, erreur: "code" });
    if (r.request().resourceType() !== "document") return r.continue();
    // L'état du serveur est écrit dans la page, comme le fait worker.js.
    return Promise.all([r.fetch().then((x) => x.text()), fetch(B + "/api/serveur?id=" + u.pathname.slice(1)).then((x) => x.text())]).then(([page, etatDit]) =>
      r.fulfill({ contentType: "text/html; charset=utf-8", body: page.replace("</title>", () => '</title><script type="application/json" id="etatServeur">' + etatDit + "</script>") }));
  });
  let canalDit = false;
  await c.routeWebSocket("**/api/canal", (w) => { const de = canalDit; setTimeout(() => { w.send(JSON.stringify({ t: "pcs", pcs: [{ ...pc, serveurs: pc.serveurs.filter((x) => x !== retire), etat: { gestion: { admin: true, peutCreer: true } } }] })); if (canalDit === de) canalDit = true; }, 300); });
  // Chargée : le canal a répondu (une page hors du compte n'en ouvre pas), puis tout est calme.
  const aller = async (id, max) => { canalDit = {}; await p.goto(B + "/" + id); await jusqua(() => canalDit === true, max); await attendre(p); };
  // Ce qui est là pour de bon dès le premier affichage : le menu, la bannière, la barre. (Les joueurs et le fil arrivent après, dans leurs squelettes.)
  await c.addInitScript(() => {
    window.sauts = []; const nom = (n) => n && n.nodeType === 1 && n.closest(".pl-menu, .haut, .banniere, .tuiles, #page") && !n.closest("#faits, #joueurs, .bas, #pvp, #carte, #progres") ? n.id || n.className : null;
    new PerformanceObserver((l) => { for (const e of l.getEntries()) for (const s of e.sources) if (nom(s.node) && (Math.abs(s.previousRect.x - s.currentRect.x) > 1 || Math.abs(s.previousRect.y - s.currentRect.y) > 1)) window.sauts.push(nom(s.node) + " " + [s.previousRect.x, s.previousRect.y, s.currentRect.x, s.currentRect.y].map(Math.round)); }).observe({ type: "layout-shift", buffered: true });
  });
  const p = suivre(await c.newPage()), erreurs = [], sauts = {};
  p.on("pageerror", (e) => erreurs.push(e.message));
  for (const id of ["survie", "pvp", "palpagos", "survie", "pvp", "palpagos"]) {   // la première visite de chacun remplit le souvenir
    await aller(id);
    sauts[id] = await p.evaluate(() => window.sauts);
  }
  await aller("survie");
  const la = await p.evaluate(() => [".pl-menu", "#geNouveau", "#poInviter", "#coConsole"].filter((s) => !document.querySelector(s)));
  verifie("changer de serveur, " + largeur + " px : rien ne bouge", !erreurs.length && !la.length && !Object.values(sauts).flat().length, { sauts, la, erreurs });
  if (largeur === 1000) { await c.close(); continue; }   // la suite ne dépend que du téléphone ou de l'ordinateur
  const etatIci = () => p.evaluate(() => ({ menu: !!document.querySelector(".pl-menu"), barres: document.querySelectorAll(".ap-poste").length, adresse: document.getElementById("adresses").textContent.includes("exemple.fr") }));
  retire = "pvp"; await aller("pvp", 1200);
  const sorti = await etatIci();
  retire = null; await aller("pvp");
  const rentre = await etatIci();
  verifie("serveur sorti du compte puis revenu, " + largeur + " px : menu et adresse suivent", !sorti.menu && !sorti.adresse && rentre.menu && rentre.barres === 1 && rentre.adresse && !erreurs.length, { sorti, rentre, erreurs });
  // Bannière : un nom et une adresse longs à toutes les largeurs (nom coupé contre l'adresse).
  await p.evaluate(() => { document.getElementById("banniereNom").textContent = "Les aventuriers du lagon perdu"; document.querySelector(".adresse.choisie dd").textContent = "les-aventuriers-du-lagon.exemple.fr"; });
  const rates = [];
  for (const l of largeur === 390 ? [360, 390, 600] : [680, 800, 901, 1016, 1181, 1300, 1900]) {
    await p.setViewportSize({ width: l, height: 860 });
    rates.push(...await p.evaluate((l) => { const b = document.getElementById("banniere").getBoundingClientRect(), h = document.getElementById("banniereNom"), n = h.getBoundingClientRect(), a = document.querySelector(".adresse.choisie").getBoundingClientRect(), c = document.querySelector(".adresse.choisie .copier").getBoundingClientRect();
      return [c.right > a.right && "Copier sort du cadre", a.right > b.right - 12 && "l'adresse sort de la bannière", getComputedStyle(h).textOverflow === "ellipsis" && h.scrollWidth > h.clientWidth && "nom coupé", n.right > a.left - 12 && n.bottom > a.top && n.top < a.bottom && "nom collé à l'adresse"].filter(Boolean).map((x) => l + " px : " + x); }, l));
  }
  verifie("bannière au nom et à l'adresse longs, page ouverte en " + largeur + " px : rien de coupé", !rates.length, rates);
  relie = false;
  await p.goto(B + "/survie"); await p.locator(".pl-entrer").waitFor({ timeout: 10000 }).catch(() => {}); await attendre(p);
  const r = await p.evaluate(() => ({ menu: !!document.querySelector(".pl-menu"), entrer: !!document.querySelector(".pl-entrer"), adresse: document.getElementById("adresses").textContent, garde: localStorage.getItem("cloudex-compte") }));
  verifie("compte coupé, " + largeur + " px : ni menu ni adresse gardés", !r.menu && r.entrer && r.garde === null && !r.adresse.includes("exemple.fr"), r);
  await c.close();
}

// ---------- « Héberger », Cloudex fermé sur un PC connu : ses étapes, sa mise à jour, et quoi faire s'il ne vient pas ----------
for (const largeur of [1100, 800]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: 820 }, deviceScaleFactor: captures ? 2 : 1 });
  const base = { pc: "a".repeat(16), nom: "PC", pseudo: "Tom", version: "1", sait: ["heberger"], serveurs: ["survie"] }, ferme = { ...base, ouvert: false, parti: "quitte", vu: Date.now() - 864e5 };
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [ferme] } }) : r.continue(); });
  await c.route(B + "/api/serveur?**", async (r) => { const rep = await r.fetch(); return r.fulfill({ response: rep, json: { ...await rep.json(), hebergeur: null } }); });   // éteint
  const ordres = []; let prise, dit; const canalDit = new Promise((vu) => { dit = vu; });
  const envoyer = (pc) => prise.send(JSON.stringify({ t: "pcs", pcs: [pc] }));
  await c.routeWebSocket("**/api/canal", (w) => { prise = w; setTimeout(() => { envoyer(ferme); dit(); }, 100); w.onMessage((brut) => { if (brut !== "ping") ordres.push(JSON.parse(brut).nom); }); });
  const p = suivre(await c.newPage()), erreurs = [], f = p.locator("dialog[open]"), nom = "« Héberger », Cloudex fermé, " + largeur + " px : ";
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.clock.install();
  await p.goto(B + "/survie"); await canalDit; await clicHeberger(p);
  await f.locator(".encours", { hasText: "Cloudex s’ouvre" }).waitFor();
  verifie(nom + "les étapes, rien à installer", !/install/i.test(await f.innerText()) && await f.locator("li").count() === 2, await f.innerText());
  await capture(p, "ouvrir-etapes-" + largeur);
  await p.clock.runFor(26000);
  await f.locator("h2", { hasText: "Cloudex ne répond pas" }).waitFor();
  await capture(p, "ouvrir-bloque-" + largeur);
  await f.locator("button", { hasText: "Cloudex.exe a disparu" }).click(); await f.last().locator("h2", { hasText: "disparu" }).waitFor(); await capture(p, "ouvrir-disparu-" + largeur);
  await f.last().locator("button", { hasText: "Fermer" }).click();
  await f.locator("button", { hasText: "Réessayer" }).click(); await f.locator(".encours", { hasText: "Cloudex s’ouvre" }).waitFor();
  await p.clock.runFor(26000); await f.locator("h2", { hasText: "Cloudex ne répond pas" }).waitFor();   // il vient après
  envoyer({ ...base, ouvert: true, etat: { mode: "libre", maj: true, progression: { texte: "Mise à jour", fait: 40, total: 100 } } });
  await p.clock.runFor(40000);
  const maj = await f.locator(".encours", { hasText: "se met à jour" }).locator("progress").evaluate((x) => x.value);
  await capture(p, "ouvrir-maj-" + largeur);
  envoyer({ ...base, ouvert: true, etat: { mode: "libre", serveur: { id: "survie", nom: "Survie" } } });
  await p.clock.runFor(3000); await jusqua(() => ordres.includes("heberger"));
  verifie(nom + "la mise à jour se voit et n'est pas prise pour une panne, puis le serveur démarre une fois", maj === 40 && ordres.filter((x) => x === "heberger").length === 1 && !(await f.count()) && !erreurs.length, { maj, ordres, erreurs });
  await c.close();
}

// ---------- antivirus d'un autre éditeur, pare-feu qui bloque, adresse bloquée : le site dit quoi faire ----------
for (const largeur of [1100, 390]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: largeur, height: 820 }, deviceScaleFactor: captures ? 2 : 1 });
  const base = { pc: "a".repeat(16), nom: "PC de Tom", pseudo: "Tom", version: "1", sait: ["heberger", "diagnostic"], serveurs: ["survie"], ouvert: true }, serveur = { id: "survie", nom: "Survie" };
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs: [base] } }) : r.continue(); });
  await c.route(B + "/api/serveur?**", async (r) => { const rep = await r.fetch(); return r.fulfill({ response: rep, json: { ...await rep.json(), hebergeur: null } }); });
  let prise;
  const etat = (e) => prise.send(JSON.stringify({ t: "pcs", pcs: [{ ...base, etat: { serveur, ...e } }] })), libre = { mode: "libre", antivirus: { nom: "Avast Antivirus", dossiers: ["C:\\Users\\Tom\\Documents\\Cloudex"] } };
  await c.routeWebSocket("**/api/canal", (w) => { prise = w; setTimeout(() => etat(libre), 100); });
  const p = suivre(await c.newPage()), erreurs = [], f = p.locator("dialog[open]");
  p.on("pageerror", (e) => erreurs.push(e.message));
  await p.goto(B + "/survie");
  await p.locator("button:visible", { hasText: "Voir quoi faire" }).waitFor(); await laisserPasser(p, 700, "GARDE_CLIC (serveur.html), qui ignore un clic sur un bouton tout juste apparu"); await capture(p, "antivirus-bandeau-" + largeur);
  await p.locator("button:visible", { hasText: "Voir quoi faire" }).click(); await f.waitFor(); await capture(p, "antivirus-exceptions-" + largeur);
  const dit = await f.innerText(), dedans = await f.evaluate((x) => x.scrollWidth <= x.clientWidth);
  await f.locator("button", { hasText: "C’est fait" }).click(); await p.locator("button:visible", { hasText: "Voir quoi faire" }).waitFor({ state: "detached" });
  etat({ mode: "libre", box: { etat: "bloque", cas: "ferme", fai: "free", externe: 25601, interne: 25565, proto: "TCP", parefeu: "Norton 360", adresse: "http://mafreebox.freebox.fr/" } });
  await f.waitFor(); await capture(p, "antivirus-parefeu-" + largeur);
  const parefeu = await f.innerText();
  etat({ mode: "moi", etat: "enligne", souciAdresse: { code: "box", probleme: "Tes potes ne peuvent pas entrer.", raison: "r", solution: "Relance le serveur." } });
  await p.locator("text=Tes potes ne peuvent pas entrer. Relance le serveur.").first().waitFor();
  verifie("antivirus, " + largeur + " px : quoi faire, une seule fois, et l'adresse bloquée se voit", /Gérer|Exceptions/.test(dit) && dit.includes("Documents\\Cloudex") && /Norton 360/.test(parefeu) && !erreurs.length && dedans
    && await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth), { dit, parefeu, erreurs });
  await c.close();
}

// ---------- « Héberger », navigateur sur un autre compte que le PC : l'autre onglet prend la suite, et un pote qui héberge ferme la fenêtre ----------
for (const suite of ["autre compte", "pote"]) {
  if (!tour()) continue;
  const c = await contexteNeuf({ viewport: { width: 1100, height: 820 } }), id = (x, ouvert) => ({ pc: x.repeat(16), nom: "PC", pseudo: "Tom", version: "1", sait: ["heberger"], serveurs: ["survie"], ouvert, parti: ouvert ? undefined : "quitte", vu: 1 });
  let pcs = [id("a", false)], hote = null, dit; const canalDit = new Promise((vu) => { dit = vu; });
  await c.route("**/*", (r) => { const u = new URL(r.request().url()); return u.origin !== B ? r.abort() : u.pathname === "/api/compte" ? r.fulfill({ json: { relie: true, pseudo: "Tom", serveurs: ["survie"], pcs } }) : r.continue(); });
  await c.route(B + "/api/serveur?**", async (r) => { const rep = await r.fetch(), j = await rep.json(); return r.fulfill({ response: rep, json: { ...j, hebergeur: hote && j.hebergeur } }); });
  await c.routeWebSocket("**/api/canal", (w) => { setTimeout(() => { w.send(JSON.stringify({ t: "pcs", pcs: [id("a", false)] })); dit(); }, 100); });
  const p = suivre(await c.newPage()), f = p.locator("dialog[open]");
  await p.clock.install();
  await p.goto(B + "/survie"); await canalDit; await clicHeberger(p);
  await f.locator(".encours").waitFor(); await p.clock.runFor(26000);
  await f.locator("button", { hasText: "Réessayer" }).click(); await f.locator("li", { hasText: "La page se rouvre" }).waitFor();
  if (suite === "pote") { hote = true; await sonder(p); } else pcs = [id("b", true)];
  await p.clock.runFor(4000);
  if (suite === "pote") await f.waitFor({ state: "detached" }); else await f.locator("h2", { hasText: "Ça continue dans l’autre onglet" }).waitFor();
  verifie("« Héberger », " + suite + " : la fenêtre suit", true);
  await c.close();
}

// ---------- sans être connecté : les boutons du haut restent à droite, côte à côte, rien ne dépasse ----------
for (const [fiche, largeur] of [[true, 800], [true, 390], [false, 1101], [false, 901], [false, 700]]) {
  if (!tour()) continue;
  const p = await ouvrir("/survie" + (fiche ? "#joueur/" + uuid(1) : ""), largeur);
  const r = await p.evaluate(() => { const l = [...document.querySelectorAll("#hebergerHaut, .pl-entrer")].filter((x) => x.offsetWidth).map((x) => x.getBoundingClientRect()), h = document.querySelector(".haut-dedans");
    return { fiche: !document.getElementById("fiche").hidden, boutons: l.length, ecart: l.length > 1 ? Math.round(l[1].left - l[0].right) : 0, droite: Math.round(h.getBoundingClientRect().right - parseFloat(getComputedStyle(h).paddingRight) - l.at(-1).right), deborde: document.documentElement.scrollWidth - innerWidth }; });
  verifie((fiche ? "fiche d'un joueur, " : "page d'un visiteur, ") + largeur + " px : « Héberger » et « Se connecter » ensemble à droite", r.fiche === fiche && r.deborde <= 0 && r.boutons === (largeur > 760 ? 2 : 1) && r.ecart <= 24 && r.droite <= 1, r);
  await capture(p, (fiche ? "fiche" : "page") + "-visiteur-" + largeur);
  await p.context().close();
}

// ---------- pseudo refusé parce qu'il vient d'une autre connexion : « Laisser entrer » ----------
for (const largeur of [1280, 390]) {
  if (!tour()) continue;
  etat.essai = { pseudo: "Mae", quand: Date.now() - 3 * 60e3, ici: false };
  const q = await ouvrir("/survie", largeur), autre = q.locator("#cestMoi");
  await autre.locator("b").waitFor();
  const sans = await autre.locator("button").count();
  await capture(q, "cest-moi-ailleurs-" + largeur);
  await q.context().close();
  etat.essai.ici = true;
  const p = await ouvrir("/survie", largeur), n = p.locator("#cestMoi");
  await n.locator("button", { hasText: "Laisser entrer" }).waitFor();
  const demande = await n.innerText();
  await capture(p, "cest-moi-" + largeur);
  await n.locator("button", { hasText: "Laisser entrer" }).click();
  await n.locator("b", { hasText: "Mae peut entrer." }).waitFor();
  await capture(p, "cest-moi-fait-" + largeur);
  const boutons = await n.locator("button").count();
  verifie("« Laisser entrer », " + largeur + " px : l'essai refusé se voit, un clic ouvre la connexion ; d'une autre connexion, pas de bouton", demande.includes("Mae n’a pas pu entrer") && !sans && !boutons && etat.essai === null, [demande, sans, boutons]);
  etat.essai = null;
  await p.context().close();
}

// ---------- « Installer » sans invitation dans ce navigateur : Cloudex se télécharge, le lien se colle dans sa fenêtre ----------
for (const largeur of [1280, 800]) {
  if (!tour()) continue;
  const p = await ouvrir("/survie", largeur), demandes = [];
  await p.context().route("https://github.com/**/Cloudex.zip", (r) => { demandes.push(1); return r.fulfill({ status: 204 }); });   // 204 : la page reste
  await p.locator("#hebergerHaut").click();
  await p.locator("dialog[open] button", { hasText: /^Installer$/ }).click();
  await p.locator("dialog[open] h2", { hasText: "Ça continue dans Cloudex" }).waitFor();
  await capture(p, "installer-sans-invitation-" + largeur);
  verifie("« Installer » sans invitation, " + largeur + " px : télécharge, et dit où coller le lien", demandes.length === 1 && /Rejoindre des potes/.test(await p.locator("dialog[open]").textContent()) && !p.erreurs.length, { demandes, erreurs: p.erreurs });
  await p.context().close();
}

// ---------- accueil d'une installation guidée : la liste de ses serveurs ----------
for (const largeur of [1100, 390]) {
  if (!tour()) continue;
  const p = await ouvrir("/", largeur);
  const r = await p.evaluate(() => ({ cartes: [...document.querySelectorAll(".carte")].map((c) => [c.querySelector(".nom").textContent, c.querySelector(".etat").textContent]),
    tetes: document.querySelectorAll(".joueurs img").length, plus: document.querySelector(".joueurs span").textContent, deborde: document.documentElement.scrollWidth - innerWidth }));
  verifie("liste, " + largeur + " px : en ligne d'abord, état en clair, rien ne dépasse", !p.erreurs.length && r.deborde <= 0 && r.tetes === 8 && r.plus === "+2"
    && r.cartes.map((c) => c[0]).join() === "Survie des potes du lycée,Palpagos,Créatif,Tout neuf"
    && r.cartes.map((c) => c[1].replace(/\u00a0/g, " ")).join("|") === "En ligne chez Tom|Démarre chez Kenzo|Éteint depuis 2 jours|Éteint" && !(await p.content()).includes("exemple.fr"), { ...r, erreurs: p.erreurs });
  await capture(p, "liste-" + largeur);
  // Une lecture ratée ne vide pas la liste ; une carte inchangée n'est pas refaite.
  await p.evaluate(() => { document.querySelector(".carte").id = "temoin"; });
  etat.echecs["/api/serveurs"] = 1; await sonder(p);
  const apresPanne = await p.locator(".carte").count(); await sonder(p);
  verifie("liste, " + largeur + " px : une lecture ratée garde les cartes, une carte inchangée reste la même", apresPanne === 4 && (await p.locator("#temoin").count()) === 1, apresPanne);
  await p.locator(".carte .etat").first().click({ force: true }); await attendre(p);
  verifie("liste, " + largeur + " px : toute la carte mène au serveur", new URL(p.url()).pathname === "/survie", p.url());
  await fermer(p);
}

// ---------- serveur PvP ----------
for (const largeur of [1280, 390]) {
  if (!tour()) continue;
  const p = await ouvrir("/pvp", largeur), nom = "PvP, " + largeur + " px : ";
  const vus = () => p.evaluate(() => ({ survie: ["semaine", "faits", "joueurs", "carte", "progres", "activite"].filter((x) => document.getElementById(x).offsetParent), mode: document.querySelector("#modesPvp [aria-pressed=true]").dataset.mode,
    combats: document.querySelectorAll("#listeCombats .duel").length, rangs: document.querySelectorAll("#rangsPvp .rangs li:not(.entetes)").length, squelettes: [...document.querySelectorAll("#page .squelette")].filter((x) => x.offsetParent).length, large: document.documentElement.scrollWidth }));
  let r = await vus();
  verifie(nom + "le mode le plus joué, ses combats, rien d'une survie", !r.survie.length && r.mode === "sumo" && r.combats === 8 && r.rangs === 2 && !r.squelettes && r.large <= largeur && !p.erreurs.length, { ...r, erreurs: p.erreurs });
  await capture(p, "pvp-" + largeur);
  await p.click('#modesPvp [data-mode=""]');
  verifie(nom + "« Tous les modes » se classe à l'ELO global", await p.evaluate(() => /1\s?064/.test(document.querySelector("#rangsPvp .p1").textContent)), await p.locator("#rangsPvp").innerText());
  await capture(p, "pvp-tous-" + largeur);
  await p.evaluate(() => { window.__avant = [...document.querySelectorAll("#modesPvp > *, #modePvp > *, #rangsPvp > *, #listeCombats > *")]; });
  await sonder(p); await sonder(p);
  r = await p.evaluate(() => ({ refaits: window.__avant.filter((x) => !x.isConnected).length, n: window.__avant.length, mode: document.querySelector("#modesPvp [aria-pressed=true]").dataset.mode }));
  verifie(nom + "un sondage garde le mode choisi et ne refait rien", !r.refaits && r.n > 20 && r.mode === "", r);
  // Chaque sorte de combat s'ouvre : égalité, chacun pour soi, avec et sans score.
  for (let i = 0; i < 8; i++) { await p.locator("#listeCombats .duel").nth(i).click(); await dessiner(p); const m = await p.evaluate(() => { const x = document.querySelector(".match"); return x && x.offsetParent && [...x.querySelectorAll("*")].every((e) => e.getBoundingClientRect().right <= x.getBoundingClientRect().right + 1); }); if (!m) p.erreurs.push("combat " + i); await p.keyboard.press("Escape"); await attendre(p); }
  for (const i of [1, 6]) { await p.evaluate((h) => { location.hash = h; }, "#joueur/" + uuid(i)); await attendre(p); }
  r = await vus();
  verifie(nom + "les combats et les fiches s'ouvrent, joueur sans combat compris", !p.erreurs.length && r.large <= largeur && (await p.locator("#fichePvp section").count()) === 2, { ...r, erreurs: p.erreurs });
  await fermer(p);
}
if (tour()) {
  const p = await ouvrir("/pvp-ancien");
  verifie("PvP dont le genre n'est pas encore noté : la bonne page quand même", !p.erreurs.length && (await p.locator("#listeCombats .duel").count()) === 8 && !(await p.locator("#joueurs").isVisible()) && await p.locator("#pvp").isVisible(), p.erreurs);
  await fermer(p);
}
if (tour()) {
  const p = await ouvrir("/pvp-neuf");
  verifie("PvP sans combat : la page s'affiche", !p.erreurs.length && /encore combattu/.test(await p.locator("#rangsPvp").innerText()), p.erreurs);
  await fermer(p);
}

await nav.close();
serveur.close();
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
