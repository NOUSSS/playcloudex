// Banc de l'interface de l'appli (app/ui/index.html) dans Chromium, avec l'hôte factice
// (app/src/navigateur) : aucun réseau hors de cette machine, rien n'est lancé.
// Prérequis : Playwright et son Chromium (pas dans le dépôt). Usage : node banc-interface.mjs <dépôt>
import { spawn } from "node:child_process";
import { createRequire } from "node:module";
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
} finally {
  await navigateur.close();
  serveur.kill();
}
console.log("\n" + reussis + " réussis, " + rates + " en échec");
process.exit(rates ? 1 : 0);
