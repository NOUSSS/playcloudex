// Banc de la page d'un serveur (site/serveur.html) dans un vrai navigateur, sur le faux site de
// faux-site.mjs. Toute requête qui sortirait de ce faux site est coupée : aucun réseau.
// Usage : node banc-page-site.mjs <dépôt> [dossier où écrire des captures]
// Il lui faut Playwright et son Chromium (présents dans les sessions cloud). Sans eux le banc est
// sauté : il le dit et rend 0. verifier.sh n'installe jamais rien.
import { createRequire } from "node:module";
import fs from "node:fs";
import { fauxSite } from "./faux-site.mjs";

const depot = process.argv[2], captures = process.argv[3] || null;
let chromium;
try { ({ chromium } = createRequire(import.meta.url)("playwright")); }
catch (e) { console.log("Playwright absent : banc de la page du site sauté"); process.exit(0); }
const { serveur, etat, uuid } = fauxSite(depot);
await new Promise((ok) => serveur.listen(0, "127.0.0.1", ok));
const B = "http://127.0.0.1:" + serveur.address().port;
const nav = await chromium.launch();

let ok = 0, ko = 0;
const verifie = (nom, cond, detail) => { console.log((cond ? "OK   " : "ECHEC") + " " + nom + (cond ? "" : " : " + JSON.stringify(detail))); cond ? ok++ : ko++; };
// Une page neuve (stockage du navigateur vide) à la largeur voulue, une seconde et demie après son
// ouverture. Sous 500 px, le navigateur se comporte en téléphone (écran tactile, page qui s'élargit
// dès qu'un élément dépasse).
async function ouvrir(chemin, largeur = 1280) {
  const c = await nav.newContext({ viewport: { width: largeur, height: 900 }, deviceScaleFactor: captures ? 2 : 1, isMobile: largeur < 500, hasTouch: largeur < 500 });
  await c.route("**/*", (r) => (r.request().url().startsWith(B + "/") ? r.continue() : r.abort()));
  const p = await c.newPage();
  p.erreurs = [];
  p.on("pageerror", (e) => p.erreurs.push(e.message));
  await p.goto(B + chemin);
  await p.waitForTimeout(1500);
  return p;
}
// La page relit le serveur toutes les 15 s ; revenir sur l'onglet déclenche la même lecture tout de suite.
const sonder = async (p) => { await p.evaluate(() => document.dispatchEvent(new Event("visibilitychange"))); await p.waitForTimeout(700); };
// Capture d'une zone (ou de la fenêtre), seulement si un dossier de captures est donné.
const capture = async (p, nom, zone) => {
  if (!captures) return;
  fs.mkdirSync(captures, { recursive: true });
  await (zone ? p.locator(zone).first() : p).screenshot({ path: captures + "/" + nom + ".png" });
};
const fermer = (p) => p.context().close();

// ---------- la page s'affiche ----------
for (const [chemin, jeu] of [["/test", "minecraft"], ["/pal", "palworld"]]) {
  const p = await ouvrir(chemin);
  const r = await p.evaluate(() => ({ jeu: document.body.dataset.jeu, cartes: document.querySelectorAll("#cartes > li:not(.squelette)").length, squelettes: [...document.querySelectorAll("#page .squelette")].filter((x) => x.offsetParent).length }));
  verifie(chemin + " : la page s'affiche (" + jeu + ")", r.jeu === jeu && r.cartes > 0 && r.squelettes === 0 && !p.erreurs.length, { ...r, erreurs: p.erreurs });
  await fermer(p);
}

// ---------- un sondage sans changement ne refait rien (plan 014) ----------
for (const chemin of ["/test", "/pal"]) {
  const p = await ouvrir(chemin);
  await p.evaluate(() => {
    const zones = { cartes: "#cartes > li", fil: "#fil > li", adresses: "#adresses > *", jeux: "#jeux > *", classements: "#listeClassements > *" };
    window.__avant = Object.fromEntries(Object.entries(zones).map(([k, s]) => [k, [...document.querySelectorAll(s)]]));
    window.__anims = [];
    document.addEventListener("animationstart", (e) => window.__anims.push(e.animationName), true);
  });
  await p.locator("#cartes a.carte").nth(1).focus();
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
{
  const p = await ouvrir("/test");
  await p.evaluate(() => { window.__cartes = [...document.querySelectorAll("#cartes > li")]; });
  await p.locator("#cartes a.carte").nth(1).focus();   // Kenzo, en jeu
  etat.enJeu = ["Tom"];                                 // Kenzo quitte la partie
  await sonder(p);
  const r = await p.evaluate(() => ({ gardees: window.__cartes.filter((x) => x.isConnected).length, total: window.__cartes.length,
    kenzo: [...document.querySelectorAll("#cartes a.carte")].find((a) => a.getAttribute("aria-label") === "Fiche de Kenzo").querySelector(".vu").textContent,
    enLigne: document.querySelector("#enLigne").textContent, foyer: document.activeElement.getAttribute("aria-label") }));
  verifie("un joueur quitte la partie : sa carte et le compteur changent", /^Vu /.test(r.kenzo) && r.enLigne === "1", r);
  verifie("un joueur quitte la partie : seule sa carte est refaite", r.gardees === r.total - 1, r);
  verifie("un joueur quitte la partie : le foyer du clavier passe à sa nouvelle carte", r.foyer === "Fiche de Kenzo", r);
  // Une adresse change : sa ligne est refaite, et le choix du jeu agit bien sur les lignes en place.
  etat.adresses = { java: "nouvelle.exemple.com", bedrock: "survie.wdn.gg" };
  await sonder(p);
  const choisies = () => p.evaluate(() => [...document.querySelectorAll("#adresses .adresse.choisie dd")].map((x) => x.textContent));
  await p.locator("#jeux button", { hasText: "Bedrock" }).click();
  const bedrock = await choisies();
  await p.locator("#jeux button", { hasText: "Java" }).click();
  const java = await choisies();
  verifie("une adresse change : le choix du jeu montre une seule adresse, la bonne", bedrock.join() === "survie.wdn.gg" && java.join() === "nouvelle.exemple.com", { bedrock, java });
  etat.enJeu = ["Tom", "Kenzo"];
  etat.adresses = { java: "survie.exemple.com", bedrock: "survie.wdn.gg" };
  await fermer(p);
}

// ---------- pannes passagères et fiche introuvable (plan 015) ----------
{
  // La carte et les progrès échouent une fois : ils reviennent au sondage suivant.
  etat.echecs["/api/carte"] = 1; etat.echecs["/api/progres"] = 1;
  let p = await ouvrir("/test");
  await sonder(p);
  let r = await p.evaluate(() => ({ carte: !document.querySelector("#carte").hidden, progres: !document.querySelector("#progres").hidden, forme: JSON.parse(localStorage.getItem("cloudex-forme-test") || "{}").carte }));
  verifie("carte et progrès en panne une fois : revenus au sondage suivant", r.carte && r.progres, r);
  verifie("carte en panne : « pas de carte » n'est pas retenu dans le navigateur", r.forme !== false, r);
  await fermer(p);

  // Les joueurs échouent une fois : à leur retour, les progrès portent leurs noms.
  etat.echecs["/api/joueurs"] = 1;
  p = await ouvrir("/test");
  r = await p.evaluate(() => ({ visible: !document.querySelector("#progres").hidden, comptes: document.querySelector("#categoriesProgres").textContent }));
  verifie("joueurs en panne : pas de progrès à « 0/15 » en attendant", !r.visible || !/ 0\/15/.test(r.comptes), r);
  await sonder(p); await sonder(p);
  r = await p.evaluate(() => ({ cartes: document.querySelectorAll("#cartes > li:not(.squelette)").length, visible: !document.querySelector("#progres").hidden, comptes: document.querySelector("#categoriesProgres").textContent }));
  verifie("joueurs revenus : les progrès sont redessinés avec eux", r.cartes === 12 && r.visible && /Minecraft 1\/15/.test(r.comptes), r);
  await capture(p, "015-progres-apres-le-retour-des-joueurs", "#progres");
  await fermer(p);

  // Le serveur ne répond pas au premier affichage : la page le dit, puis se remplit toute seule.
  etat.echecs["/api/serveur"] = 99;
  p = await ouvrir("/test");
  r = await p.evaluate(() => document.querySelector("#etatSous").textContent.trim());
  verifie("serveur sans réponse au premier affichage : la page le dit", r === "Pas de réponse", r);
  await capture(p, "015-serveur-sans-reponse");
  etat.echecs["/api/serveur"] = 0;
  await sonder(p); await p.waitForTimeout(800);
  r = await p.evaluate(() => ({ cartes: document.querySelectorAll("#cartes > li:not(.squelette)").length, sous: document.querySelector("#etatSous").textContent }));
  verifie("serveur revenu : la page se remplit, le message s'en va", r.cartes === 12 && !/réponse/.test(r.sous), r);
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
    return { nom: document.querySelector("#ficheNom").textContent, titre: document.title, squelettes: vus("#fiche .squelette") + vus("#fiche .ebauche"),
      reste: ["fichePuces", "ficheTuiles", "vueStuff", "vueInventaire", "vueStats", "vueProgres"].map((id) => document.getElementById(id)).filter((x) => x.offsetParent && x.textContent.trim()).map((x) => x.id) }; });
  const propre = (r) => r.nom === "Joueur introuvable" && r.squelettes === 0 && !r.reste.length && !/Kenzo|Jean Michel/.test(r.titre);
  p = await ouvrir("/test#joueur/" + uuid(99));
  r = await fiche(p);
  verifie("Minecraft, joueur introuvable (lien direct) : pas de squelette", propre(r), r);
  await fermer(p);
  p = await ouvrir("/test#joueur/" + uuid(2));
  await p.locator("#ongletStats").click();
  await p.evaluate((u) => { location.hash = "#joueur/" + u; }, uuid(99));
  await p.waitForTimeout(600);
  r = await fiche(p);
  verifie("Minecraft, joueur introuvable après la fiche d'un autre : rien de l'autre", propre(r), r);
  await capture(p, "015-fiche-introuvable-minecraft");
  await p.evaluate((u) => { location.hash = "#joueur/" + u; }, uuid(2));
  await p.waitForTimeout(900);
  r = await p.evaluate(() => ({ nom: document.querySelector("#ficheNom").textContent, onglets: !!document.querySelector("#fiche .sous-onglets").offsetParent, corps: !!document.querySelector("#ficheCorps img") && !!document.querySelector("#ficheCorps").offsetParent, cases: document.querySelectorAll("#vueStuff .slot").length }));
  verifie("puis une vraie fiche : elle revient entière", r.nom === "Kenzo" && r.onglets && r.corps && r.cases > 30, r);
  await fermer(p);
  p = await ouvrir("/pal#joueur/" + "1".repeat(32));
  await p.evaluate(() => { location.hash = "#joueur/" + "9".repeat(32); });
  await p.waitForTimeout(600);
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

// ---------- fin des cas (chaque plan ajoute les siens au-dessus de cette ligne) ----------
await nav.close();
serveur.close();
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
