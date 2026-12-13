// Banc de l'interface de l'appli (app/ui/index.html) dans Chromium, avec l'hôte factice
// (app/src/navigateur) : aucun réseau hors de cette machine, rien n'est lancé.
// Prérequis : Playwright et son Chromium (pas dans le dépôt). Usage : node banc-interface.mjs <dépôt>
import { spawn } from "node:child_process";
import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
const { chromium } = createRequire(import.meta.url)("playwright");

const depot = process.argv[2];
const port = 8100 + Math.floor(Math.random() * 800);
const serveur = spawn(process.execPath, [depot + "/app/src/navigateur/servir.mjs", String(port)], { stdio: ["ignore", "pipe", "inherit"] });
await new Promise((ok) => serveur.stdout.once("data", ok));
const navigateur = await chromium.launch();
let reussis = 0, rates = 0;
const verifier = (nom, bon, detail) => {
  console.log((bon ? "OK   " : "ECHEC") + " " + nom + (bon || !detail ? "" : " : " + detail));
  bon ? reussis++ : rates++;
};

// Une page sur l'interface : tout ce qui n'est pas cette machine est coupé (polices, images du site).
async function ouvrir(requete, largeur = 1000, hauteur = 820) {
  const page = await navigateur.newPage({ viewport: { width: largeur, height: hauteur } });
  await page.route("**/*", (r) => (new URL(r.request().url()).hostname === "localhost" ? r.continue() : r.abort()));
  await page.goto("http://localhost:" + port + "/" + requete);
  await page.waitForSelector("#cadre[data-vue]");
  // Les actions envoyées à l'hôte, pour les relire.
  await page.evaluate(() => {
    window.actionsEnvoyees = [];
    const hote = window.chrome.webview, envoi = hote.postMessage.bind(hote);
    hote.postMessage = (m) => { window.actionsEnvoyees.push(m); envoi(m); };
  });
  return page;
}
const actions = (page, nom) => page.evaluate((n) => window.actionsEnvoyees.filter((m) => m.action === n), nom);
// Le même état renvoyé par l'hôte, comme le sondage du cloud ou une progression.
const memeEtat = async (page) => { await page.evaluate(() => window.hoteFactice.envoyerEtat()); await page.waitForTimeout(50); };

try {
  // ---- Bandeaux : un état identique ne doit pas remplacer les boutons ----
  {
    const page = await ouvrir("");
    const accepter = page.locator("#bandeaux button", { hasText: "Accepter" }).first();
    await accepter.waitFor();
    const boite = await accepter.boundingBox();
    await page.mouse.move(boite.x + boite.width / 2, boite.y + boite.height / 2);
    await page.mouse.down();
    await memeEtat(page);
    await page.mouse.up();
    await page.waitForTimeout(50);
    verifier("bandeau : le clic à cheval sur un état identique part quand même", (await actions(page, "acces")).length === 1);
    await page.close();
  }
  {
    const page = await ouvrir("");
    const refuser = page.locator("#bandeaux button", { hasText: "Refuser" }).first();
    await refuser.focus();
    await memeEtat(page);
    verifier("bandeau : le focus clavier reste sur le bouton après un état identique",
      await page.evaluate(() => document.activeElement && document.activeElement.textContent === "Refuser"));
    await page.close();
  }
  {
    // Un état qui change vraiment les bandeaux doit, lui, être affiché.
    const page = await ouvrir("");
    await page.locator("#bandeaux button", { hasText: "Accepter" }).first().click();
    await page.waitForTimeout(100);
    verifier("bandeau : une demande traitée disparaît", (await page.locator("#bandeaux button", { hasText: "Accepter" }).count()) === 0);
    await page.close();
  }

  // ---- Sauvegardes : la liste n'est refaite que si elle change ----
  {
    const page = await ouvrir("?s=test");
    await page.click("#btnGerer");
    const t = Date.now();
    const liste = { type: "sauvegardes", serveur: "test", taillePc: 52428800, liste: [
      { id: "g42", date: t - 3600000, par: "Tom", cloud: true, actuelle: true },
      { id: "g41", date: t - 7200000, par: "Kenzo92", cloud: true, actuelle: false },
    ] };
    await page.evaluate((m) => window.hoteFactice.poster(m), liste);
    const revenir = page.locator("#svListe button", { hasText: "Revenir ici" }).first();
    await revenir.waitFor();
    const boite = await revenir.boundingBox();
    await page.mouse.move(boite.x + boite.width / 2, boite.y + boite.height / 2);
    await page.mouse.down();
    await memeEtat(page);
    await page.mouse.up();
    await page.waitForTimeout(50);
    verifier("sauvegardes : le clic sur « Revenir ici » à cheval sur un état ouvre la confirmation",
      await page.evaluate(() => !document.getElementById("modal").hidden));
    await page.close();
  }

  // ---- Serveur affiché changé sans la page (lien du site, serveur supprimé) : « Gérer » et les fenêtres se ferment ----
  {
    // Ce que fait l'appli quand le site ouvre cloudex://serveur/<id> : elle affiche cet autre serveur.
    const lienDuSite = async (page, id) => {
      await page.evaluate((i) => window.chrome.webview.postMessage({ action: "choisir", id: i }), id);
      await page.waitForFunction((nom) => document.title.endsWith(nom), "Créatif");
    };
    // Le dernier état reçu, pour en renvoyer un sans serveur (le dernier vient d'être supprimé).
    const garderEtats = (page) => page.evaluate(() => window.chrome.webview.addEventListener("message", (ev) => { if (ev.data.type === "etat") window.dernierEtat = ev.data; }));
    const ouvert = (page, id) => page.evaluate((i) => !document.getElementById(i).hidden, id);

    let page = await ouvrir("?s=test");
    await page.click("#btnGerer");
    await lienDuSite(page, "creatif");
    verifier("Gérer : se ferme quand un autre serveur s'affiche", !(await ouvert(page, "feuille")));
    await page.close();

    page = await ouvrir("?s=test");
    await garderEtats(page);
    await memeEtat(page);
    await page.click("#btnGerer");
    await page.evaluate(() => window.hoteFactice.poster(Object.assign({}, window.dernierEtat, { serveur: null, serveurs: [] })));
    await page.waitForFunction(() => !document.getElementById("accueil").hidden);
    verifier("Gérer : se ferme quand il n'y a plus de serveur", !(await ouvert(page, "feuille")));
    await page.close();

    page = await ouvrir("?s=test");
    await page.click("#btnGerer");
    await page.click("#ongletReglages");
    await page.click("#btnSupprimer");
    const titre = await page.textContent("#modalTitre");
    await lienDuSite(page, "creatif");
    verifier("fenêtre : « " + titre + " » se ferme quand un autre serveur s'affiche", !(await ouvert(page, "modal")));
    await page.close();

    // Les fenêtres qui ne parlent pas du serveur affiché restent.
    page = await ouvrir("?s=test");
    await page.evaluate(() => window.hoteFactice.poster({ type: "pseudo", actuel: "" }));
    await page.waitForSelector("#modal:not([hidden])");
    await lienDuSite(page, "creatif");
    verifier("fenêtre : le pseudo demandé reste quand un autre serveur s'affiche", await ouvert(page, "modal"));
    await page.close();

    page = await ouvrir("?s=test");
    await page.evaluate(() => window.hoteFactice.poster({ type: "serveurSupprime", id: "foret", nom: "La forêt" }));
    await page.waitForSelector("#modal:not([hidden])");
    await lienDuSite(page, "creatif");
    verifier("fenêtre : « Serveur supprimé » reste quand un autre serveur s'affiche", await ouvert(page, "modal"));
    await page.close();

    // Les actions qui visent le serveur affiché disent lequel.
    page = await ouvrir("?s=test");
    await page.click("#btnGerer");
    const t = Date.now();
    await page.evaluate((m) => window.hoteFactice.poster(m), { type: "sauvegardes", serveur: "test", taillePc: 0, liste: [
      { id: "g:42", date: t - 3600000, par: "Tom", cloud: true, actuelle: true },
      { id: "g:41", date: t - 7200000, par: "Kenzo92", cloud: true, actuelle: false },
    ] });
    await page.locator("#svListe button", { hasText: "Revenir ici" }).first().click();
    await page.locator("#modalBoutons button", { hasText: "Revenir à cette sauvegarde" }).click();
    const retours = await actions(page, "revenir");
    verifier("action : « revenir » dit pour quel serveur", retours.length === 1 && retours[0].pour === "test" && retours[0].id === "g:41", JSON.stringify(retours));
    await page.click("#ongletReglages");
    await page.click("#btnSupprimer");
    await page.locator("#modalBoutons button", { hasText: "Supprimer" }).click();
    const suppressions = await actions(page, "supprimerServeur");
    verifier("action : « supprimerServeur » dit pour quel serveur", suppressions.length === 1 && suppressions[0].pour === "test", JSON.stringify(suppressions));
    await page.close();

    // Côté appli (lu dans la source, rien n'est compilé ici) : chaque action de la liste existe, et le refus aussi.
    page = await ouvrir("?s=test");
    const source = await page.evaluate(async () => (await fetch("/")).text());
    const liste = (/const ACTIONS_DU_SERVEUR = \[([^\]]*)\]/.exec(source) || ["", ""])[1].match(/"[a-zA-Z]+"/g) || [];
    const appli = readFileSync(depot + "/app/src/Cloudex.cs", "utf8");
    const absentes = liste.filter((a) => !appli.includes("case " + a + ":"));
    verifier("appli : les actions du serveur affiché sont connues de Cloudex.cs, qui refuse celles d'un autre",
      liste.length >= 10 && absentes.length === 0 && appli.includes('Json.Texte(message, "pour")') && appli.includes("void RefuserAutreServeur("),
      liste.length + " action(s) dans la page" + (absentes.length ? ", inconnues : " + absentes.join(", ") : ""));
    await page.close();
  }

  // ---- Clavier : sous « Gérer » ou une fenêtre, rien ne reçoit le focus ; il revient d'où il était parti ----
  {
    // Où est le focus : la couche (ou « page ») et l'identifiant ou le texte de l'élément.
    const focus = (page) => page.evaluate(() => {
      const a = document.activeElement;
      if (!a || a === document.body) return "page";
      const c = a.closest("#modal, #creation, #feuille, #cadre, #accueil");
      return (c ? c.id : "?") + ":" + (a.id || a.textContent.trim().slice(0, 20) || a.className);
    });
    // Tab plusieurs fois : la liste des couches traversées.
    const tabuler = async (page, fois) => {
      const vues = new Set();
      for (let i = 0; i < fois; i++) { await page.keyboard.press("Tab"); vues.add((await focus(page)).split(":")[0]); }
      return [...vues].filter((c) => c !== "page");
    };
    const inerte = (page, id) => page.evaluate((i) => document.getElementById(i).inert === true, id);

    let page = await ouvrir("?s=test");
    await page.focus("#btnGerer");
    await page.keyboard.press("Enter");
    verifier("clavier : « Gérer » ouverte, l'écran dessous est inerte", await inerte(page, "cadre"));
    verifier("clavier : « Gérer » ouverte, le focus est dans la feuille", (await focus(page)).startsWith("feuille:"), await focus(page));
    let couches = await tabuler(page, 30);
    verifier("clavier : Tab ne sort pas de « Gérer »", couches.join() === "feuille", couches.join(", "));
    await page.keyboard.press("Escape");
    verifier("clavier : « Gérer » fermée, le focus revient sur le bouton Gérer", (await focus(page)) === "cadre:btnGerer", await focus(page));
    verifier("clavier : « Gérer » fermée, l'écran n'est plus inerte", !(await inerte(page, "cadre")));
    await page.close();

    // Une fenêtre ouverte depuis « Gérer ».
    page = await ouvrir("?s=test");
    await page.click("#btnGerer");
    await page.click("#ongletReglages");
    await page.focus("#btnSupprimer");
    await page.keyboard.press("Enter");
    verifier("clavier : fenêtre ouverte, « Gérer » et l'écran sont inertes", (await inerte(page, "feuille")) && (await inerte(page, "cadre")));
    couches = await tabuler(page, 12);
    verifier("clavier : Tab ne sort pas de la fenêtre", couches.join() === "modal", couches.join(", "));
    await page.locator("#modalBoutons button", { hasText: "Annuler" }).click();
    verifier("clavier : fenêtre fermée, le focus revient sur le bouton qui l'avait ouverte", (await focus(page)) === "feuille:btnSupprimer", await focus(page));
    verifier("clavier : fenêtre fermée, « Gérer » n'est plus inerte", !(await inerte(page, "feuille")) && (await inerte(page, "cadre")));
    // Fenêtre sans bouton (l'appli travaille) : le focus est sur la fenêtre, pas derrière.
    await page.click("#btnSupprimer");
    await page.locator("#modalBoutons button", { hasText: "Supprimer" }).click();
    await page.waitForFunction(() => document.getElementById("modalTexte").textContent === "Suppression…");
    verifier("clavier : fenêtre sans bouton, le focus est sur la fenêtre", (await focus(page)).startsWith("modal:"), await focus(page));
    await page.close();

    // « Créer un serveur », ouverte depuis « Ajouter un serveur ».
    page = await ouvrir("?s=test");
    await page.focus("#btnAjouter");
    await page.keyboard.press("Enter");
    await page.locator("#modalBoutons button", { hasText: "Créer un serveur" }).click();
    await page.waitForSelector("#creation:not([hidden])");
    verifier("clavier : « Créer un serveur » ouverte, l'écran dessous est inerte", await inerte(page, "cadre"));
    couches = await tabuler(page, 40);
    verifier("clavier : Tab ne sort pas de « Créer un serveur »", couches.join() === "creation", couches.join(", "));
    await page.keyboard.press("Escape");
    verifier("clavier : « Créer un serveur » fermée, le focus revient sur le bouton « + »", (await focus(page)) === "cadre:btnAjouter", await focus(page));
    await page.close();
  }

  // ---- Démarrage : la page n'attend pas la feuille de polices de Google ----
  {
    const page = await navigateur.newPage({ viewport: { width: 1000, height: 820 } });
    // Une feuille de polices lente, jouée ici même (rien ne part sur internet) : 3 secondes, puis une feuille vide.
    await page.route("**/*", (r) => {
      const hote = new URL(r.request().url()).hostname;
      if (hote === "localhost") return r.continue();
      if (hote !== "fonts.googleapis.com") return r.abort();
      setTimeout(() => r.fulfill({ status: 200, contentType: "text/css", body: "/* polices */" }).catch(() => {}), 3000);
    });
    const depart = Date.now();
    await page.goto("http://localhost:" + port + "/?s=test", { waitUntil: "commit" });
    // Le titre porte le nom du serveur une fois le premier état reçu, donc après « pret ».
    await page.waitForFunction(() => document.title.startsWith("Cloudex – "), null, { timeout: 10000 });
    const attente = Date.now() - depart;
    verifier("démarrage : la page est prête sans attendre la feuille de polices (retardée de 3 s)", attente < 1500, attente + " ms");
    await page.waitForFunction(() => [...document.styleSheets].some((f) => (f.href || "").includes("fonts.googleapis.com") && f.media.mediaText !== "print"), null, { timeout: 10000 })
      .then(() => verifier("démarrage : la feuille de polices arrivée en retard est appliquée", true),
            () => verifier("démarrage : la feuille de polices arrivée en retard est appliquée", false));
    await page.close();
  }
  // ---- Onglet Joueurs : Sons of the Forest seulement, les joueurs de Minecraft sont sur le site ----
  {
    const page = await ouvrir("?s=foret");
    const erreurs = [];
    page.on("pageerror", (e) => erreurs.push(String(e)));
    await page.click("#btnGerer");
    await page.click("#ongletJoueurs");
    const t = Date.now();
    const objet = (id, nom, cat, n, plus) => Object.assign({ id, nom, cat, n, icone: null }, plus || {});
    await page.evaluate((m) => window.hoteFactice.poster(m), { type: "joueurs", serveur: "foret", donnees: { jeu: "sotf", lu: t, source: "cloud", majMonde: t, parQui: "Tom",
      partie: { jours: 12, saison: "Été" },
      joueurs: [
        { uuid: "a1", nom: "Tom", hote: true, derniere: t, pos: [10, 20, 30], force: 3, forceProgres: 0.4, vie: 80, vieMax: 100, faim: 50, soif: 60, repos: 70, endurance: 90, maladie: 0,
          rapide: [objet(1, "Hache", "armes", 1), null], tenu: objet(2, "Lance", "armes", 1), mains: [], armure: [objet(3, "Armure d’os", "vetements", 1, { points: 30, max: 40, slot: 0 })], vetements: [],
          inventaire: [objet(4, "Baies", "soins", 12), objet(5, "Corde", "materiaux", 3)], fabriques: [objet(6, "Flèche", "armes", 5)] },
        { uuid: "b2", nom: "Léa", derniere: t - 86400000, vie: 100, faim: 100, soif: 100, repos: 100, endurance: 100, inventaire: [] },
      ] } });
    await page.waitForSelector("#jrFiche .fiche-haut");
    const lu = () => page.evaluate(() => ({ cartes: document.querySelectorAll("#jrListe .jr-carte").length, lignes: document.querySelectorAll("#jrFiche .ligne-sotf").length,
      jauges: document.querySelectorAll("#jrFiche .jauges-sotf .barre").length, silhouette: !!document.querySelector("#jrFiche .case.silhouette svg"),
      nom: (document.querySelector("#jrFiche h3") || {}).textContent || "", texte: document.getElementById("jrFiche").textContent }));
    const tom = await lu();
    verifier("Sons of the Forest : la fiche d'un personnage se dessine",
      tom.cartes === 3 && tom.lignes === 3 && tom.jauges === 5 && tom.silhouette && tom.nom.startsWith("Tom") && !erreurs.length, JSON.stringify(tom).slice(0, 200) + " " + erreurs.join(" | "));
    await page.locator("#jrListe .jr-carte", { hasText: "Léa" }).click();
    const lea = await lu();
    verifier("Sons of the Forest : on passe d'un personnage à l'autre", lea.nom === "Léa" && lea.texte.includes("Inventaire vide.") && !erreurs.length, lea.nom + " " + erreurs.join(" | "));
    await page.locator("#jrListe .jr-carte", { hasText: "La partie" }).click();
    const partie = await lu();
    verifier("Sons of the Forest : « La partie » s'ouvre", partie.texte.length > 0 && !erreurs.length, erreurs.join(" | "));
    await page.close();
  }
  {
    const page = await ouvrir("");
    await page.evaluate(() => { window.open = () => null; });   // le lien ne doit pas partir sur internet
    await page.locator("#chips .joueur").first().click();
    await page.waitForTimeout(50);
    const liens = await actions(page, "lien");
    verifier("Minecraft : le clic sur un joueur en ligne ouvre sa fiche sur le site, pas un onglet de l'appli",
      liens.length === 1 && /#joueur\//.test(liens[0].url) && await page.evaluate(() => document.getElementById("feuille").hidden), JSON.stringify(liens));
    // Dans le source de la page : plus rien de l'ancien onglet Joueurs de Minecraft.
    const source = await page.evaluate(async () => (await fetch("/")).text());
    const restes = ["panneauInventaire", "panneauStats", "panneauProgres", "function jauges(", "function icones(", "function lieux(", "function grille(", "function ouvrirFiche(",
      "inv-mc", "jrSite", "DIMENSIONS", "MODES", "sousOnglet", "nomVoulu"].filter((x) => source.includes(x));
    verifier("page : plus de reste de l'ancien onglet Joueurs de Minecraft", restes.length === 0, restes.join(", "));
    await page.close();
  }
  // ---- Goûts du propriétaire : pas de petit texte maigre, filets de 2 px dans « Gérer » ----
  for (const [nom, requete, clics] of [["le poste", "", []], ["Gérer, Qui peut entrer", "", ["#btnGerer", "#ongletAcces"]],
    ["Gérer, Réglages", "", ["#btnGerer", "#ongletReglages"]], ["Gérer, Sauvegardes", "?s=test", ["#btnGerer"]]]) {
    const page = await ouvrir(requete);
    for (const s of clics) await page.click(s);
    if (requete === "?s=test") {
      await page.evaluate(() => window.hoteFactice.poster({ type: "sauvegardes", serveur: "test", taillePc: 52428800, liste: [
        { id: "g42", date: Date.now() - 3600000, par: "Tom", cloud: true, actuelle: true },
        { id: "g41", date: Date.now() - 7200000, par: "Kenzo92", cloud: false, sorte: "avant-retour", actuelle: false } ] }));
      await page.waitForSelector("#svListe .sv-ligne");
    }
    await page.waitForTimeout(100);
    const r = await page.evaluate(() => {
      // Textes visibles de 12 px ou moins, hors police à chasse fixe (console, adresses, codes).
      const maigres = new Set(), fins = new Set();
      const marche = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
      for (let n = marche.nextNode(); n; n = marche.nextNode()) {
        const e = n.parentElement;
        if (!n.textContent.trim() || !e.getClientRects().length || e.closest("script, style")) continue;
        const style = getComputedStyle(e);
        if (style.visibility === "hidden" || /mono/i.test(style.fontFamily)) continue;
        if (parseFloat(style.fontSize) <= 12 && Number(style.fontWeight) < 500) maigres.add((e.id ? "#" + e.id : e.tagName.toLowerCase() + "." + e.className) + " « " + n.textContent.trim().slice(0, 30) + " »");
      }
      // Filets des listes de « Gérer ».
      for (const e of document.querySelectorAll("#feuille .feuille-tete, #feuille .rangs, #feuille .acces, #feuille .note-reglages, #feuille .sv-ligne, #feuille .qui-entre li")) {
        if (!e.getClientRects().length) continue;
        const style = getComputedStyle(e);
        for (const cote of ["Top", "Bottom"])
          if (style["border" + cote + "Style"] !== "none" && parseFloat(style["border" + cote + "Width"]) < 2) fins.add(e.id ? "#" + e.id : "." + e.className.split(" ")[0]);
      }
      return { maigres: [...maigres], fins: [...fins] };
    });
    verifier(nom + " : aucun petit texte en graisse maigre", r.maigres.length === 0, r.maigres.join(", "));
    verifier(nom + " : filets de 2 px", r.fins.length === 0, r.fins.join(", "));
    await page.close();
  }
} finally {
  await navigateur.close();
  serveur.kill();
}
console.log("\n" + reussis + " réussis, " + rates + " en échec");
process.exit(rates ? 1 : 0);
