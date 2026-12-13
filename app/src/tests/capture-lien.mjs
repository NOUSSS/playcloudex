// Capture de la question « Ajouter … ? » posée après un lien cloudex:// (plan 031).
// Usage : node capture-lien.mjs <port de servir.mjs> <fichier.png>
import { createRequire } from "node:module";
const { chromium } = createRequire(import.meta.url)("playwright");
const [, , port, sortie] = process.argv;
const nav = await chromium.launch();
const page = await nav.newPage({ viewport: { width: 1180, height: 760 }, deviceScaleFactor: 2 });
await page.goto("http://localhost:" + port + "/?s=principal&e=libre&lien=" + encodeURIComponent("Le serveur de Tom"));
await page.waitForTimeout(1200);
const visible = await page.evaluate(() => !document.getElementById("modal").hidden);
const titre = await page.evaluate(() => document.getElementById("modalTitre").textContent);
await page.screenshot({ path: sortie });
console.log("question affichée : " + visible + (visible ? " (« " + titre + " »)" : ""));
await nav.close();
