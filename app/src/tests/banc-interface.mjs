// Banc de l'interface de l'appli (app/ui/index.html) dans Chromium, avec l'hôte factice
// (app/src/navigateur) : aucun réseau hors de cette machine, rien n'est lancé. La page du site
// que l'appli affiche à la place de son écran est une fausse page d'une ligne, fabriquée ici (sauf
// un cas, qui charge la vraie, servie par faux-site.mjs).
// Prérequis : Playwright et son Chromium (pas dans le dépôt). Usage : node banc-interface.mjs <dépôt> [captures]
import { spawn } from "node:child_process";
import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
import { fauxSite } from "./faux-site.mjs";
import { enMorceaux, partie, tour } from "./morceaux.mjs";
const { chromium } = createRequire(import.meta.url)("playwright");

const depot = process.argv[2], captures = process.argv[3] || null;   // dossier de captures, facultatif
await enMorceaux();
const port = 8100 + partie * 200 + Math.floor(Math.random() * 200);
const serveur = spawn(process.execPath, [depot + "/app/src/navigateur/servir.mjs", String(port)], { stdio: ["ignore", "pipe", "inherit"] });
await new Promise((ok) => serveur.stdout.once("data", ok));
const navigateur = await chromium.launch();
let reussis = 0, rates = 0;
const verifier = (nom, bon, detail) => {
  console.log((bon ? "OK   " : "ECHEC") + " " + nom + (bon || !detail ? "" : " : " + detail));
  bon ? reussis++ : rates++;
};

// Une page sur l'interface : tout ce qui n'est pas cette machine est coupé (polices, images du site),
// sauf la page du serveur dans l'iframe, jouée ici par un faux site : « absent » (le serveur n'est pas
// sur le site, l'écran de l'appli revient), « pret » (la page prend la place) ou « muet » (requête
// coupée, la page ne s'annonce jamais), ou une fonction qui répond elle-même. `horloge` : celle de Playwright, installée avant le chargement.
const ORIGINE_SITE = "https://cloudex.exemple.fr";
async function ouvrir(requete, largeur = 1000, hauteur = 820, site = "absent", horloge = false) {
  const page = await navigateur.newPage({ viewport: { width: largeur, height: hauteur } });
  page.setDefaultTimeout(60000);   // le runner porte d'autres jobs
  page.pagesDuSite = [];   // les pages que le faux site a servies
  await page.route("**/*", (r) => {
    const demande = r.request(), adresse = new URL(demande.url());
    if (adresse.hostname === "localhost") return r.continue();
    if (typeof site === "function" && adresse.origin === ORIGINE_SITE) return site(r, adresse);
    if (site === "muet" || adresse.origin !== ORIGINE_SITE || demande.resourceType() !== "document") return r.abort();
    page.pagesDuSite.push(demande.url());
    return r.fulfill({ status: 200, contentType: "text/html; charset=utf-8",
      body: '<!doctype html><script>parent.postMessage({ cloudex: "' + site + '" }, "*")</script>' });
  });
  // Arrêtée d'emblée : seul fastForward la fait avancer, même sur une machine lente.
  if (horloge) { await page.clock.install({ time: 0 }); await page.clock.pauseAt(1000); }
  // Les pages du site qui se sont annoncées : leur cadre existe bien avant, sur une machine chargée.
  await page.addInitScript(() => { window.annonces = []; addEventListener("message", (ev) => window.annonces.push(ev.source)); });
  await page.goto("http://localhost:" + port + "/" + requete);
  // L'hôte factice répond par minuterie : avancer à petits pas jusqu'à l'attente de la page, pas plus.
  for (const fin = Date.now() + 60000; horloge && Date.now() < fin && !(await page.$('#cadre[data-integre="attente"]'));) await page.clock.runFor(20);
  await page.waitForSelector("#cadre[data-vue]");
  // Serveur absent du site : on rend la page une fois le premier état reçu (un serveur affiché porte
  // data-jeu, l'accueil cache le cadre) et l'écran de l'appli revenu. Sans page (accueil, Sons of the
  // Forest), l'attribut data-integre n'est jamais posé : rien à attendre.
  if (site === "absent")
    await page.waitForFunction(() => { const c = document.getElementById("cadre"); return (c.hidden || c.dataset.jeu) && !c.hasAttribute("data-integre"); });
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
  if (tour()) {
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
  if (tour()) {
    const page = await ouvrir("");
    const refuser = page.locator("#bandeaux button", { hasText: "Refuser" }).first();
    await refuser.focus();
    await memeEtat(page);
    verifier("bandeau : le focus clavier reste sur le bouton après un état identique",
      await page.evaluate(() => document.activeElement && document.activeElement.textContent === "Refuser"));
    await page.close();
  }
  if (tour()) {
    // Un état qui change vraiment les bandeaux doit, lui, être affiché.
    const page = await ouvrir("");
    await page.locator("#bandeaux button", { hasText: "Accepter" }).first().click();
    await page.waitForTimeout(100);
    verifier("bandeau : une demande traitée disparaît", (await page.locator("#bandeaux button", { hasText: "Accepter" }).count()) === 0);
    await page.close();
  }

  // ---- Sauvegardes : la liste n'est refaite que si elle change ----
  if (tour()) {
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
  if (tour()) {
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
    // Le monde recule pour tout le monde : rien ne part tant que le nom du serveur (« Test ») n'est pas tapé.
    await page.keyboard.type("Tes");
    await page.keyboard.press("Enter");
    verifier("sauvegardes : pas de retour sans le nom du serveur tapé",
      (await actions(page, "revenir")).length === 0 && await page.locator("#modalBoutons button", { hasText: "Revenir à cette sauvegarde" }).isDisabled());
    await page.keyboard.type("T ");
    await page.keyboard.press("Enter");
    await page.waitForTimeout(100);
    verifier("sauvegardes : Entrée avec le bon nom ferme la fenêtre (le bouton qui l'a ouverte ne se reclique pas)",
      await page.evaluate(() => document.getElementById("modal").hidden));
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
      liste.length >= 9 && absentes.length === 0 && appli.includes('Json.Texte(message, "pour")') && appli.includes("void RefuserAutreServeur("),
      liste.length + " action(s) dans la page" + (absentes.length ? ", inconnues : " + absentes.join(", ") : ""));
    await page.close();
  }

  // ---- Clavier : sous « Gérer » ou une fenêtre, rien ne reçoit le focus ; il revient d'où il était parti ----
  if (tour()) {
    // Où est le focus : la couche (ou « page ») et l'identifiant ou le texte de l'élément.
    const focus = (page) => page.evaluate(() => {
      const a = document.activeElement;
      if (!a || a === document.body) return "page";
      const c = a.closest("#modal, #creation, #ajout, #feuille, #cadre, #accueil");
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
    verifier("clavier : « Ajouter un serveur » ouverte, l'écran dessous est inerte", await inerte(page, "cadre"));
    couches = await tabuler(page, 20);
    verifier("clavier : Tab ne sort pas de « Ajouter un serveur »", couches.join() === "ajout", couches.join(", "));
    await page.click("#btnNeuf");
    await page.waitForSelector("#creation:not([hidden])");
    verifier("clavier : « Créer un serveur » ouverte, l'écran dessous est inerte", await inerte(page, "cadre"));
    couches = await tabuler(page, 40);
    verifier("clavier : Tab ne sort pas de « Créer un serveur »", couches.join() === "creation", couches.join(", "));
    await page.keyboard.press("Escape");
    verifier("clavier : « Créer un serveur » fermée, le focus revient sur le bouton « + »", (await focus(page)) === "cadre:btnAjouter", await focus(page));
    await page.close();
  }

  // ---- « + » : importer un monde de ce PC, ouvrir celui qui est déjà un serveur, phrase de compte ----
  if (tour()) {
    const envois = (page) => page.evaluate(() => {
      window.envoisBanc = []; const pont = window.chrome.webview, avant = pont.postMessage.bind(pont);
      pont.postMessage = (m) => { window.envoisBanc.push(m); avant(m); };
    });
    const dernier = (page, action) => page.evaluate((a) => window.envoisBanc.filter((m) => m.action === a).pop() || null, action);
    let page = await ouvrir("?s=test");
    await envois(page);
    await page.click("#btnAjouter");
    const importer = (nom) => page.getByRole("button", { name: "Importer " + nom }).click();
    await page.getByRole("button", { name: "Importer Château" }).waitFor();
    // Choisi à la main, puis devenu un serveur : la recherche suivante le dit.
    const choisi = { jeu: "minecraft", chemin: "D:\\Mondes\\Ferme", nom: "Ferme", version: "1.21.10", taille: 1e6, date: 1.7e12, refus: null };
    const poster = (m) => page.evaluate((x) => window.hoteFactice.poster(x), m);
    await poster({ type: "mondeChoisi", monde: choisi });
    const avant = await page.getByRole("button", { name: "Importer Ferme" }).count();
    await poster({ type: "mondesTrouves", mondes: [{ jeu: "minecraft", chemin: "C:\\saves\\Chateau", nom: "Château", version: "1.21.10", taille: 96e6, date: 1.7e12, refus: null }, { ...choisi, deja: { id: "ferme", nom: "Ma ferme" } }] });
    verifier("import : un monde choisi à la main puis importé devient « Ouvrir »", avant === 1 && (await page.getByRole("button", { name: "Importer Ferme" }).count()) === 0
      && (await page.getByRole("button", { name: "Ouvrir Ma ferme" }).count()) === 1);
    verifier("import : un monde moddé ne propose pas de bouton", (await page.getByRole("button", { name: /Usine/ }).count()) === 0);
    await importer("Château");
    const versions = await page.locator("#creaVersion option").evaluateAll((o) => o.map((x) => x.value));
    verifier("import Minecraft : jamais une version plus vieille que le monde (1.21.10)", versions.length > 0 && !versions.some((v) => /^1\.21(\.\d)?$|^1\.(1\d|20)/.test(v)), versions.join(", "));
    await page.click("#creaValider");
    let m = await dernier(page, "creer");
    verifier("import Minecraft : la création part avec le dossier du monde", m && m.jeu !== "palworld" && /Chateau$/.test(m.source || "") && m.nom === "Château", JSON.stringify(m));
    await page.close();

    page = await ouvrir("?s=test");
    await envois(page);
    await page.click("#btnAjouter");
    await page.getByRole("button", { name: "Importer Partie en coop" }).click();
    await page.fill("#creaNom", "Ile");
    await page.click("#creaValider");
    m = await dernier(page, "creer");
    verifier("import Palworld : la création part avec la partie en coop", m && m.jeu === "palworld" && /3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5D$/.test(m.source || ""), JSON.stringify(m));
    await page.close();

    // Un monde importé ne reste pas accroché à une création neuve ouverte ensuite.
    page = await ouvrir("?s=test");
    await envois(page);
    await page.click("#btnAjouter");
    await page.getByRole("button", { name: "Importer Château" }).click();
    await page.keyboard.press("Escape");
    await page.click("#btnAjouter");
    await page.click("#btnNeuf");
    await page.fill("#creaNom", "Neuf");
    // Une version trop neuve plante Geyser : aucun joueur Bedrock n'entrait (23/12/2026).
    const choisie = await page.locator("#creaVersion").inputValue();
    await page.selectOption("#creaVersion", "26.4.1");
    const aide = await page.locator("#creaAide").innerText();
    await page.selectOption("#creaVersion", choisie);
    verifier("création : la version stable d'office, et prévenu si on en prend une en test", choisie === "26.3" && /Bedrock/.test(aide)
      && !/Bedrock/.test(await page.locator("#creaAide").innerText()), choisie + " | " + aide);
    await page.click("#creaValider");
    m = await dernier(page, "creer");
    verifier("création neuve après un import abandonné : aucun monde repris", m && !m.source, JSON.stringify(m));
    await page.close();

    page = await ouvrir("?s=test");
    await page.click("#btnAjouter");
    await page.getByRole("button", { name: "Ouvrir Palworld" }).click();
    await page.waitForFunction(() => document.title.includes("Palworld"));
    verifier("monde déjà enregistré : « Ouvrir » mène à son serveur", await page.locator("#ajout").isHidden());
    await page.close();

    page = await navigateur.newPage({ viewport: { width: 1000, height: 820 } });
    await page.goto("http://localhost:" + port + "/?vide");
    await page.waitForSelector("#accueil:not([hidden])");
    await page.click("#btnRetrouver");
    await page.fill("#champCode", "lampe tigre");
    await page.click("#btnRejoindre");
    verifier("accueil : une phrase incomplète est refusée sur place", (await page.innerText("#aideCode")).length > 0);
    await page.fill("#champCode", "Lampe tigre océan, biscuit");
    await page.click("#btnRejoindre");
    await page.waitForFunction(() => document.getElementById("accueil").hidden, null, { timeout: 45000 }).catch(() => {});
    verifier("accueil : la phrase de compte ramène les serveurs", await page.locator("#accueil").isHidden());
    for (const cas of ["oui", "refus"]) {
      await page.goto("http://localhost:" + port + "/?vide&invitation=" + cas);
      const attente = page.locator(".attente-navigateur", { hasText: "On ouvre" });
      await attente.waitFor();
      const muet = await page.locator(".tuiles").isHidden();
      await attente.waitFor({ state: "hidden", timeout: 45000 });
      verifier("invitation (" + cas + ") : rien à choisir, puis " + (cas === "oui" ? "le serveur" : "le menu et l'erreur"),
        muet && (cas === "oui" ? await page.locator("#accueil").isHidden() : await page.locator(".tuiles").isVisible() && (await page.innerText("#aideCode")).includes("code")));
    }
    await page.close();
  }

  // ---- Installation guidée : Cloudex tout neuf ----
  if (tour()) {
    const neuf = async (suite, largeur = 1000) => {
      const page = await navigateur.newPage({ viewport: { width: largeur, height: 720 } });
      await page.goto("http://localhost:" + port + "/?installer=" + suite);
      await page.waitForSelector("#btnCreerMes:visible");
      return page;
    };
    const attendre = (page, texte) => page.locator("#encartInstall", { hasText: texte }).waitFor({ timeout: 45000 });
    const capture = (page, nom) => captures && page.screenshot({ path: captures + "/installation-" + nom + ".png" });
    let page = await neuf("comptes,carte,erreur,mail");
    await capture(page, "accueil");
    await page.click("#btnCreerMes");
    await page.click("#btnConnecter");
    await page.locator("#btnRouvrir").waitFor();
    await page.click("#btnRetourAccueil");
    await page.waitForTimeout(1800);   // l'hôte allait continuer : après « Retour », rien ne revient
    verifier("installation : « Retour » pendant la connexion ramène au bouton, et y reste", await page.locator("#btnConnecter").isVisible() && await page.locator("#btnConnecter").isEnabled());
    await page.click("#btnConnecter");
    await attendre(page, "Choisis celui");
    await page.locator("#comptesCloudflare button", { hasText: "Le club de jeux" }).click();
    await attendre(page, "Le stockage est gratuit");
    await capture(page, "carte");
    await page.click("#btnEncart");
    await attendre(page, "Internet");
    await page.click("#btnEncart");
    await attendre(page, "Confirme ton adresse mail");
    await page.click("#btnEncart");
    await page.locator("#btnPret").waitFor({ timeout: 45000 });
    await capture(page, "prete");
    verifier("installation : toutes les étapes sont faites, avec l'adresse du site",
      await page.locator("#etapesInstall li.fait").count() === 4 && (await page.innerText("#etapesInstall")).includes("cloudex-web."));
    await page.click("#btnSiteOk");
    await page.locator(".adresse-site", { hasText: "cloudex.exemple.fr" }).waitFor({ timeout: 45000 }).catch(() => {});
    verifier("installation : le site passe sur son domaine sans quitter l'écran", (await page.innerText(".adresse-site")) === "cloudex.exemple.fr" && await page.locator("#btnPret").isVisible());
    await page.click("#btnPret");
    verifier("installation : « Créer mon premier serveur » ouvre la création", await page.locator("#creation").isVisible());
    // Même liste d'étapes aux deux endroits : le style de l'une ne doit pas défaire l'autre.
    await page.fill("#creaNom", "Survie");
    await page.locator("#creaAide", { hasText: "Choisis un domaine" }).waitFor({ timeout: 45000 }).catch(() => {});
    verifier("adresse : aucun domaine relié, on ne crée pas encore", await page.locator("#creaValider").isDisabled());
    await page.click("#btnDomaine");
    await page.locator("#menuDomaine button", { hasText: "exemple.fr" }).click();
    await page.locator("#suiteDomaine", { hasText: "page de Cloudflare" }).waitFor({ timeout: 45000 }).catch(() => {});
    await capture(page, "accord-domaine");
    verifier("adresse : l'accord de Cloudflare est attendu sous l'adresse", await page.locator("#suiteDomaine").isVisible() && await page.locator("#creaValider").isDisabled());
    await page.locator("#creaValider:enabled").waitFor({ timeout: 45000 }).catch(() => {});
    verifier("adresse : le domaine relié est pris", (await page.innerText("#btnDomaine")) === ".exemple.fr" && await page.locator("#suiteDomaine").isHidden());
    await page.click("#creaValider");
    // L'étape ne dure que 700 ms : les deux se regardent d'un coup, sinon elle finit entre deux lectures.
    const vues = await page.waitForFunction(() => ["spin", "barre"].every((c) => {
      const e = document.querySelector("#creaEtapes li.encours ." + c);
      return e && e.checkVisibility({ visibilityProperty: true }) && e.getBoundingClientRect().width > 0;
    }), null, { timeout: 45000 }).then(() => true, () => false);
    await capture(page, "creation");
    verifier("création : la roue de l'étape en cours et sa barre se voient", vues);
    await page.close();

    page = await neuf("retrouvee", 520);
    verifier("installation : rien ne dépasse dans une fenêtre étroite", await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth && document.getElementById("accueil").scrollWidth <= innerWidth));
    await page.click("#btnCreerMes");
    await page.click("#btnConnecter");
    await page.waitForFunction(() => document.getElementById("accueil").hidden, null, { timeout: 45000 }).catch(() => {});
    verifier("installation retrouvée : ses serveurs reviennent tout seuls", await page.locator("#accueil").isHidden());
    await page.close();

    page = await neuf("");
    await page.click("#btnRejoindreDes");
    await page.fill("#champCode", "ABCD-EFGH-JKMN");
    await page.click("#btnRejoindre");
    await page.waitForFunction(() => document.getElementById("aideCode").textContent.includes("@"));
    await page.fill("#champCode", "abcd-efgh-jkmn@cloudex-7f3k2p");
    await page.click("#btnRejoindre");
    await page.waitForFunction(() => document.getElementById("accueil").hidden, null, { timeout: 45000 }).catch(() => {});
    verifier("rejoindre : le code entier d'un pote ouvre son serveur", await page.locator("#accueil").isHidden());
    await page.close();
  }

  // ---- Adresse gratuite deSEC, sans quitter la création ----
  if (tour()) {
    const page = await navigateur.newPage({ viewport: { width: 560, height: 700 } });
    await page.goto("http://localhost:" + port + "/?s=test&domaines=pret,refus&mail");
    await page.waitForFunction(() => document.title.startsWith("Cloudex – "));
    await page.click("#btnAjouter");
    await page.click("#btnNeuf");
    await page.fill("#creaNom", "Survie");
    await page.locator("#btnDomaine", { hasText: "exemple.fr" }).waitFor({ timeout: 45000 });
    await page.click("#btnDomaine");
    const [champ, menu] = await page.evaluate(() => [document.getElementById("btnDomaine").parentElement, document.getElementById("menuDomaine")].map((e) => { const r = e.getBoundingClientRect(); return { haut: r.top, bas: r.bottom }; }));
    verifier("menu du domaine : entier dans une fenêtre basse, sans couvrir l'adresse", menu.haut >= 0 && menu.bas <= 700 && (menu.haut >= champ.bas || menu.bas <= champ.haut), JSON.stringify([champ, menu]));
    // L'événement d'un défilement d'avant le clic, arrivé après l'ouverture (PC lent).
    await page.evaluate(() => document.querySelector("#creation .dialog").dispatchEvent(new Event("scroll")));
    verifier("menu du domaine : un défilement déjà fini ne le ferme pas", await page.locator("#menuDomaine").isVisible());
    await page.keyboard.press("Escape");
    verifier("menu du domaine : Échap ferme le menu, pas la création", await page.locator("#menuDomaine").isHidden() && await page.locator("#creation").isVisible());
    await page.click("#btnDomaine");
    await page.locator("#menuDomaine button", { hasText: "deSEC" }).click();
    await page.fill("#desecNom", "kenzo");
    await page.fill("#desecMail", "kenzo@exemple.fr");
    await page.locator("#desecImage img").waitFor();
    await page.fill("#desecLettres", "faux");
    const image = await page.getAttribute("#desecImage", "data-id");
    await page.press("#desecLettres", "Enter");
    await page.waitForFunction((avant) => !["null", avant].includes(document.getElementById("desecImage").dataset.id), image, { timeout: 45000 }).catch(() => {});
    verifier("deSEC : image mal recopiée, une nouvelle arrive et le mail reste tapé (Entrée ne crée pas le serveur)", await page.locator("#desecErreur").isVisible()
      && await page.inputValue("#desecMail") === "kenzo@exemple.fr" && await page.inputValue("#desecLettres") === "" && await page.locator("#creaForm").isVisible());
    await page.fill("#desecLettres", "K7F2Q");
    await page.click("#desecGo");
    await page.locator("#suiteDomaine", { hasText: "kenzo@exemple.fr" }).waitFor({ timeout: 45000 }).catch(() => {});
    verifier("deSEC : le mail à ouvrir est annoncé", (await page.innerText("#suiteDomaine")).includes("reçu par mail"));
    await page.click("#btnDomaine");
    await page.locator("#menuDomaine button", { hasText: "exemple.fr" }).click();
    verifier("deSEC : pendant l'attente, un domaine prêt se prend", (await page.innerText("#btnDomaine")) === ".exemple.fr" && await page.locator("#suiteDomaine").isHidden());
    await page.click("#btnDomaine");
    await page.locator("#menuDomaine button", { hasText: "deSEC" }).click();
    await page.locator("#suiteDomaine", { hasText: "kenzo@exemple.fr" }).waitFor({ timeout: 45000 }).catch(() => {});
    verifier("deSEC : revenir au menu reprend l'attente du mail, sans tout refaire", (await page.innerText("#suiteDomaine")).includes("reçu par mail"));
    await page.evaluate(() => window.ouvrirMail());
    await page.locator("#creaValider:enabled").waitFor({ timeout: 45000 }).catch(() => {});
    verifier("deSEC : le lien cliqué, l'adresse est prise", (await page.innerText("#btnDomaine")) === ".kenzo.dedyn.io");
    await page.click("#creaValider");
    await page.locator("#creaSuivi", { hasText: "survie.kenzo.dedyn.io" }).waitFor({ timeout: 45000 }).catch(() => {});
    verifier("deSEC : le serveur est créé sur cette adresse", (await page.innerText("#creaSuivi")).includes("survie.kenzo.dedyn.io"));
    await page.close();
  }

  // ---- Démarrage : la page n'attend pas la feuille de polices de Google ----
  if (tour()) {
    const page = await navigateur.newPage({ viewport: { width: 1000, height: 820 } });
    // Une feuille de polices jouée ici même (rien ne part sur internet), retenue tant que la page n'est pas
    // prête : une page qui l'attendrait ne le serait jamais, quelle que soit la vitesse de la machine.
    let livrer;
    const liberee = new Promise((ok) => { livrer = ok; });
    await page.route("**/*", async (r) => {
      const hote = new URL(r.request().url()).hostname;
      if (hote === "localhost") return r.continue();
      if (hote !== "fonts.googleapis.com") return r.abort();
      await liberee;
      return r.fulfill({ status: 200, contentType: "text/css", body: "/* polices */" }).catch(() => {});
    });
    await page.goto("http://localhost:" + port + "/?s=test", { waitUntil: "commit" });
    // Le titre porte le nom du serveur une fois le premier état reçu, donc après « pret ».
    const prete = await page.waitForFunction(() => document.title.startsWith("Cloudex – "), null, { timeout: 45000 }).then(() => true, () => false);
    verifier("démarrage : la page est prête sans attendre la feuille de polices", prete);
    livrer();
    await page.waitForFunction(() => [...document.styleSheets].some((f) => (f.href || "").includes("fonts.googleapis.com") && f.media.mediaText !== "print"), null, { timeout: 45000 })
      .then(() => verifier("démarrage : la feuille de polices arrivée en retard est appliquée", true),
            () => verifier("démarrage : la feuille de polices arrivée en retard est appliquée", false));
    await page.close();
  }
  // ---- Onglet Joueurs : Sons of the Forest seulement, les joueurs de Minecraft sont sur le site ----
  if (tour()) {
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
  if (tour()) {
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
  // ---- Réglages : rien ne part avant « Enregistrer », et rien ne se perd en quittant ----
  if (tour()) {
    const page = await ouvrir("?e=enligne");
    const barre = () => page.evaluate(() => !document.getElementById("barreReglages").classList.contains("cachee"));
    await page.click("#btnGerer");
    await page.click("#ongletReglages");
    await page.click("#partieBascules label:has-text('PvP')");
    await page.selectOption("#partieChoix label:has-text('Difficulté') select", "hard");
    verifier("réglages : la barre dit les deux changements, rien n'est parti", (await barre()) && (await page.locator("#pucesReglages .rg-puce").count()) === 2 && (await actions(page, "changerReglages")).length === 0);
    await page.keyboard.press("Escape");
    await page.click("#ongletSauvegardes");
    await page.click("#btnFermerFeuille");
    verifier("réglages : on ne quitte pas avec des changements en attente", await page.evaluate(() => !document.getElementById("vueReglages").hidden && !document.getElementById("feuille").hidden));
    await page.click("#pucesReglages .rg-puce:has-text('PvP') button");
    verifier("réglages : la croix remet la valeur d'avant", await page.isChecked("#partieBascules label:has-text('PvP') input"));
    // Un état qui arrive (toutes les deux secondes) ne remet pas la valeur d'avant.
    await page.evaluate(() => window.chrome.webview.postMessage({ action: "reglages" }));
    await page.waitForTimeout(100);
    await page.click("#btnEnregistrer");
    const partis = await actions(page, "changerReglages");
    verifier("réglages : « Enregistrer » n'envoie que ce qui a changé, pour ce serveur", partis.length === 1 && partis[0].difficulte === "hard" && !("pvp" in partis[0]) && partis[0].pour === "principal", JSON.stringify(partis));
    await page.waitForFunction(() => document.getElementById("barreReglages").classList.contains("cachee"));
    verifier("réglages : enregistrés, on peut quitter", await page.evaluate(() => { document.getElementById("btnFermerFeuille").click(); return document.getElementById("feuille").hidden; }));
    await page.close();
  }
  if (tour()) {
    const page = await ouvrir("?e=enligne&reglagesRates");
    await page.click("#btnGerer");
    await page.click("#ongletReglages");
    await page.click("#partieBascules label:has-text('PvP')");
    await page.click("#btnEnregistrer");
    await page.waitForFunction(() => /Pas enregistré/.test(document.getElementById("barreTitre").textContent));
    verifier("réglages : refusés, ils restent dans la barre et se renvoient", (await page.locator("#pucesReglages .rg-puce").count()) === 1 && (await page.isEnabled("#btnEnregistrer")));
    await page.close();
  }

  // ---- Goûts du propriétaire : pas de petit texte maigre, filets de 2 px dans « Gérer » ----
  for (const [nom, requete, clics] of [["le poste", "", []], ["Gérer, Réglages", "?e=enligne", ["#btnGerer", "#ongletReglages", "#verifComptes + span"]],
    ["Gérer, Sauvegardes", "?s=test", ["#btnGerer"]]]) {
    if (!tour()) continue;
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
      for (const e of document.querySelectorAll("#feuille .feuille-tete, #feuille .rg-tuile, #feuille .rg-barre, #feuille .sv-ligne")) {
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

  // ---- Page du site dans l'appli : l'écran de l'appli est caché tant que la page ne s'est pas annoncée ----
  if (tour()) {
    // Où en est l'écran : l'attribut de #cadre (null : l'écran de l'appli), ce qui se voit et ce qui reçoit les clics.
    const ecran = (page) => page.evaluate(() => ({
      integre: document.getElementById("cadre").getAttribute("data-integre"),
      appli: getComputedStyle(document.querySelector("#cadre > .app")).visibility,
      vueSite: getComputedStyle(document.getElementById("vueSite")).display,
      clics: document.getElementById("cadreSite") && getComputedStyle(document.getElementById("cadreSite")).pointerEvents,
      adresse: document.getElementById("cadreSite") && document.getElementById("cadreSite").getAttribute("src") }));
    // Le focus demandé sans attendre (page.focus attendrait un bouton caché) : true s'il est pris.
    const prendFocus = (page, id) => page.evaluate((i) => { document.getElementById(i).focus(); return document.activeElement.id === i; }, id);
    const attendre = (page, selecteur) => page.waitForSelector(selecteur, { state: "attached", timeout: 45000 }).then(() => true, () => false);
    const PAGE_TEST = ORIGINE_SITE + "/test?appli";

    // Site muet (injoignable) : l'attente, puis l'écran de l'appli au bout de 3 s (horloge de Playwright, rien n'est attendu pour de vrai).
    let page = await ouvrir("?s=test", 1000, 820, "muet", true);
    await attendre(page, '#cadre[data-integre="attente"]');
    let e = await ecran(page);
    verifier("page du site : muette, l'écran de l'appli est caché en l'attendant",
      e.integre === "attente" && e.appli === "hidden" && e.adresse === PAGE_TEST && !(await prendFocus(page, "btnGerer")), JSON.stringify(e));
    verifier("page du site : muette, l'iframe ne prend pas les clics pendant l'attente", e.clics === "none" && e.vueSite === "block", JSON.stringify(e));
    await page.clock.fastForward(2000);
    e = await ecran(page);
    verifier("page du site : muette, l'attente dure encore au bout de 2 s", e.integre === "attente" && e.appli === "hidden", JSON.stringify(e));
    await page.clock.fastForward(1000);
    e = await ecran(page);
    verifier("page du site : muette, l'écran de l'appli revient au bout de 3 s et « Gérer » prend le focus",
      e.integre === null && e.appli === "visible" && e.vueSite === "none" && (await prendFocus(page, "btnGerer")), JSON.stringify(e));
    await page.clock.resume();
    // Site toujours muet : changer de serveur ne refait pas attendre (l'hôte garde ses boutons).
    await page.evaluate(() => window.chrome.webview.postMessage({ action: "choisir", id: "creatif" }));
    await page.waitForFunction(() => document.title.endsWith("Créatif"));
    e = await ecran(page);
    verifier("page du site : muette une fois, le serveur suivant ne refait pas attendre",
      e.integre === null && e.appli === "visible", JSON.stringify(e));
    await page.close();

    // Serveur absent du site : l'écran de l'appli revient dès que la page le dit.
    const depart = Date.now();
    page = await ouvrir("?s=test");
    const duree = Date.now() - depart;
    e = await ecran(page);
    verifier("page du site : serveur absent, l'écran de l'appli est là sans attendre les 3 s",
      e.integre === null && e.appli === "visible" && duree < 6000 && page.pagesDuSite.join() === PAGE_TEST && (await prendFocus(page, "btnGerer")),
      duree + " ms " + JSON.stringify(e) + " " + page.pagesDuSite.join());

    // Absent retenu : revenir à ce serveur ne repasse pas par l'attente. Chaque changement de
    // data-integre est noté (l'attente d'un faux site qui répond aussitôt ne se verrait pas autrement).
    await page.evaluate(() => {
      window.integreVus = [];
      new MutationObserver((l) => l.forEach(() => window.integreVus.push(document.getElementById("cadre").getAttribute("data-integre"))))
        .observe(document.getElementById("cadre"), { attributes: true, attributeFilter: ["data-integre"] });
    });
    const choisir = async (id, nom) => {
      await page.evaluate((i) => window.chrome.webview.postMessage({ action: "choisir", id: i }), id);
      await page.waitForFunction((n) => document.title.endsWith(n), nom);
    };
    await choisir("creatif", "Créatif");
    await page.waitForFunction(() => window.integreVus.length >= 2, null, { timeout: 45000 }).catch(() => {});
    const autre = await page.evaluate(() => window.integreVus.splice(0).map(String).join());
    await choisir("test", "Test");
    await page.waitForTimeout(200);
    const retour = await page.evaluate(() => window.integreVus.map(String).join());
    e = await ecran(page);
    verifier("page du site : serveur absent retenu, y revenir ne repasse pas par l'attente",
      autre === "attente,null" && retour === "" && e.integre === null && e.appli === "visible" && e.adresse === PAGE_TEST,
      "autre serveur : " + autre + " ; retour : " + retour + " " + JSON.stringify(e));
    await page.close();

    // Page prête : elle prend la place de l'écran de l'appli et reçoit les clics.
    page = await ouvrir("?s=test", 1000, 820, "pret");
    await attendre(page, '#cadre[data-integre=""]');
    e = await ecran(page);
    verifier("page du site : prête, elle remplace l'écran de l'appli et reçoit les clics",
      e.integre === "" && e.appli === "hidden" && e.vueSite === "block" && e.clics !== "none" && page.pagesDuSite[0] === PAGE_TEST && page.pagesDuSite.filter((x) => x === PAGE_TEST).length === 1, JSON.stringify(e));
    // Changer de serveur : la page choisie se montre dès le clic dans la barre, et revenir ne recharge rien.
    const cliquer = (nom) => page.evaluate((n) => {
      [...document.querySelectorAll("#listeServeurs .srv")].find((b) => b.textContent.includes(n)).click();
      return document.getElementById("cadreSite").getAttribute("src");
    }, nom);
    // La page de Créatif se charge d'avance, une fois celle de Test prête.
    await page.waitForFunction(() => [...document.querySelectorAll("#vueSite iframe")].some((f) => f.src.includes("/creatif?") && window.annonces.includes(f.contentWindow)), null, { timeout: 45000 }).catch(() => {});
    const aussitot = await cliquer("Créatif");
    await page.waitForFunction(() => document.title.endsWith("Créatif"));
    await attendre(page, '#cadre[data-integre=""]');
    const retour2 = await cliquer("Test");
    await page.waitForFunction(() => document.title.endsWith("Test"));
    verifier("page du site : montrée dès le clic dans la barre, et pas rechargée au retour",
      aussitot === ORIGINE_SITE + "/creatif?appli" && retour2 === PAGE_TEST && page.pagesDuSite.filter((u) => u === PAGE_TEST).length === 1,
      aussitot + " " + retour2 + " " + page.pagesDuSite.join());
    await page.close();

    // Sons of the Forest : pas de page sur le site, donc jamais d'attente (même site muet).
    page = await ouvrir("?s=foret", 1000, 820, "muet");
    await attendre(page, '#cadre[data-jeu="sotf"]');
    e = await ecran(page);
    verifier("page du site : Sons of the Forest n'en a pas, l'écran de l'appli reste", e.integre === null && e.appli === "visible" && e.adresse === null, JSON.stringify(e));
    await page.close();
  }
  // ---- La vraie page du site dans l'appli : « Gérer » reste à sa place, la tuile dit l'état de ce PC ----
  if (tour()) {
    const site = fauxSite(depot).serveur;
    await new Promise((pret) => site.listen(0, "127.0.0.1", pret));
    const page = await ouvrir("?s=test&e=enligne", 1280, 820, async (r, adresse) => {
      const rep = await fetch("http://127.0.0.1:" + site.address().port + adresse.pathname + adresse.search, { method: r.request().method(), body: r.request().postData() || undefined });
      const html = /html/.test(rep.headers.get("content-type"));
      // Dans l'appli, l'interface vient de https://appli.survie ; ici, de cette machine.
      const corps = html ? (await rep.text()).replace('"https://appli.survie"', '"http://localhost:' + port + '"') : Buffer.from(await rep.arrayBuffer());
      return r.fulfill({ status: rep.status, contentType: rep.headers.get("content-type"), body: corps });
    });
    await page.evaluate(() => { window.chrome.webview.addEventListener("message", (e) => { if (e.data.type === "etat" && !window.modele) window.modele = e.data; }); window.hoteFactice.envoyerEtat(); });
    const cadre = page.frameLocator("#cadreSite"), envoi = { texte: "Envoi du monde", fait: 70e6, total: 120e6 };
    await cadre.locator(".ap-gerer").waitFor({ timeout: 45000 });
    // Posé après celui de la page : quand il note le pseudo (le nom du cas), l'état est déjà dessiné.
    const dansSite = page.frames().find((f) => f.url().startsWith(ORIGINE_SITE + "/test"));
    await dansSite.evaluate(() => window.addEventListener("message", (e) => { if (e.data && e.data.cloudex === "etat") window.casDessine = e.data.pseudo; }));
    const cas = [["libre", { mode: "libre", etat: "arrete" }, null], ["prépare", { etat: "synchro", progression: { ...envoi, texte: "Récupération du monde" } }, "Démarre"], ["démarre", { etat: "demarrage" }, "Démarre"],
      ["en ligne", {}, "En ligne"], ["envoi en jeu", { progression: envoi }, "En ligne"], ["adresse bloquée", { souciAdresse: { code: "box", probleme: "p", raison: "r", solution: "s" } }, "Bloqué"],
      ["s'arrête", { etat: "arret" }, "S’arrête"], ["envoie", { etat: "envoi", progression: envoi }, "S’arrête"], ["autre hôte", { mode: "autre", etat: "arrete", hebergeur: { pseudo: "Tom", etat: "enligne" } }, null]];
    for (const largeur of [1280, 760]) {
      await page.setViewportSize({ width: largeur, height: 820 });
      const places = {}, mots = [];
      for (const [nom, plus, mot] of cas) {
        await page.evaluate((m) => window.hoteFactice.poster({ ...window.modele, ...m }), { ...plus, pseudo: nom + largeur });
        await dansSite.waitForFunction((x) => window.casDessine === x, nom + largeur, { timeout: 45000 });
        const v = await dansSite.evaluate(() => { const b = document.querySelector(".ap-gerer").getBoundingClientRect(); return { place: [b.x, b.y, b.width].map(Math.round).join(), dedans: b.right <= innerWidth, mot: document.getElementById("etat").textContent }; });
        (places[v.place + (v.dedans ? "" : " hors de la fenêtre")] ||= []).push(nom);
        if (mot && v.mot !== mot) mots.push(nom + " : " + v.mot);
      }
      verifier("page du site dans l'appli, " + largeur + " px : « Gérer » ne bouge dans aucun état", Object.keys(places).length === 1 && !/hors/.test(Object.keys(places)[0]), JSON.stringify(places));
      verifier("page du site dans l'appli, " + largeur + " px : la tuile dit le bon état", !mots.length, mots.join(", "));
    }
    await page.close();
    site.close();
  }
  // ---- Demandé sur le site (Fenetre.cs, MontrerLocale) : le bon écran s'ouvre, même par-dessus l'autre ----
  if (tour()) {
    const page = await ouvrir("?s=test&stockage=ok&domaines=pret", 820, 760);
    await page.evaluate(() => window.posterFactice({ type: "ecran", nom: "domaine" }));
    await page.locator("#btnDomaine:visible", { hasText: "exemple.fr" }).waitFor({ timeout: 45000 }).catch(() => {});
    const domaine = await page.locator("#btnDomaine").isVisible();
    await page.evaluate(() => window.posterFactice({ type: "ecran", nom: "site" }));
    await page.locator("#siteForm").waitFor({ timeout: 45000 }).catch(() => {});
    verifier("demandé sur le site : relier un domaine, puis changer l'adresse du site", domaine && await page.locator("#siteForm").isVisible() && await page.locator("#creation").isHidden(), domaine);
    if (captures) await page.screenshot({ path: captures + "/ecran-site.png" });
    await page.close();
  }
  // ---- Mon compte > Stockage : des versions ne partent qu'après confirmation ----
  if (tour()) {
    let page = await ouvrir("?s=test&stockage=plein", 820, 760);
    await page.click("#btnCompte");
    await page.click('#compteOnglets [data-onglet="stockage"]');
    await page.waitForSelector("#btnJours");
    await page.click("#btnJours");
    await page.click("#menuJours button:nth-child(2)");
    const avant = (await actions(page, "stockageJours")).length;
    await page.click("#modalBoutons .danger");
    await page.waitForFunction(() => /7 jours/.test((document.getElementById("btnJours") || {}).textContent));
    const envois = await actions(page, "stockageJours");
    const v = await page.evaluate(() => ({ lignes: document.querySelectorAll("#stoServeurs td:first-child").length, texte: document.querySelector(".stockage").innerText, deborde: document.documentElement.scrollWidth > innerWidth }));
    verifier("stockage : moins de jours, confirmé d'abord, puis tout suit", avant === 0 && envois.length === 1 && envois[0].jours === 7 && v.lignes === 6 && !v.deborde && !/undefined|null|NaN/.test(v.texte), JSON.stringify([avant, envois, v]));
    await page.close();
    page = await ouvrir("?s=test");
    await page.click("#btnCompte");
    verifier("stockage : pas d'onglet hors d'une installation guidée", await page.evaluate(() => document.getElementById("compteOnglets").hidden && !document.getElementById("creaQuota").textContent));
    await page.close();
  }
  // ---- La box fermée se voit avant d'héberger ----
  {
    const cas = [["upnp", "free", /Freebox/], ["upnp", "orange", /Livebox/], ["port", "bouygues", /25602/], ["ferme", "sfr", /box SFR/], ["ip", "free", /full-stack/],
      ["ip", "orange", /IPv4 dédiée/], ["mobile", "free-mobile", /4G/], ["vpn", "", /VPN/], ["parefeu", "", /Windows/], ["ipv6", "free", /IPv6/], ["upnp", "", /ta box/]];
    for (const [c, fai, texte] of cas) {
      if (!tour()) continue;
      const page = await ouvrir("?s=test&e=libre&box=" + c + (fai ? "&fai=" + fai : ""), 760, 700);
      await page.click("#btnPrincipal");
      await page.waitForSelector("#fenBox:not([hidden])");
      await page.waitForTimeout(250);
      if (captures) await page.screenshot({ path: captures + "/box-" + c + "-" + (fai || "inconnu") + ".png" });
      const v = await page.evaluate(() => ({ texte: document.querySelector("#fenBox").innerText, casse: [...document.querySelectorAll("#fenBox img")].filter((i) => !i.naturalWidth).length,
        inerte: document.getElementById("cadre").inert, deborde: document.querySelector("#fenBox .dialog").scrollWidth > document.querySelector("#fenBox .dialog").clientWidth }));
      verifier("box " + c + " " + (fai || "inconnue") + " : le réglage est dit, logos présents", texte.test(v.texte) && !v.casse && v.inerte && !v.deborde && !/undefined|null/.test(v.texte), JSON.stringify(v));
      await page.close();
    }
    if (tour()) {
    let page = await ouvrir("?s=test&e=libre&box=upnp&fai=free", 420, 760);
    await page.click("#btnPrincipal");
    await page.waitForFunction(() => /Vérification/.test(document.getElementById("btnTexte").textContent) && document.getElementById("btnPrincipal").disabled);
    await page.waitForSelector("#fenBox:not([hidden])");
    await page.click("#fenBox summary");
    await memeEtat(page);
    verifier("box : un état identique ne replie pas « à la main »", await page.evaluate(() => document.querySelector("#fenBox details").open));
    if (captures) await page.screenshot({ path: captures + "/box-etroit.png" });
    await page.click('[data-box="ouvrir"]');
    await page.waitForFunction(() => /C’est réglé/.test(document.querySelector("#fenBox").textContent), null, { timeout: 45000 });
    if (captures) await page.screenshot({ path: captures + "/box-regle.png" });
    await page.waitForFunction(() => document.getElementById("fenBox").hidden && window.hoteFactice.mode() === "moi", null, { timeout: 45000 }).catch(() => {});
    verifier("box réglée : la fenêtre le dit, puis le serveur part", await page.evaluate(() => document.getElementById("fenBox").hidden && window.hoteFactice.mode() === "moi"));
    await page.close();
    page = await ouvrir("?s=test&e=libre&box=ipv6&fai=free");
    await page.click("#btnPrincipal");
    await page.waitForSelector("#fenBox:not([hidden])");
    await page.keyboard.press("Escape");
    await page.waitForSelector("#fenBox", { state: "hidden" });
    verifier("box : Échap annule, rien n'est lancé", (await actions(page, "boxAnnuler")).length === 1 && await page.evaluate(() => window.hoteFactice.mode() === "libre" && !document.getElementById("btnPrincipal").disabled));
    await page.close();
    }
  }
} finally {
  await navigateur.close();
  serveur.kill();
}
console.log("\n" + reussis + " réussis, " + rates + " en échec");
process.exit(rates ? 1 : 0);
