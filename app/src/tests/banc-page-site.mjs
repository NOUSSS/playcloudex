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

// ---------- fin des cas (chaque plan ajoute les siens au-dessus de cette ligne) ----------
await nav.close();
serveur.close();
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
