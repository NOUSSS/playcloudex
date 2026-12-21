// Mesure ce que l'interface de Cloudex charge et consomme, dans Chromium (le moteur de WebView2),
// hors Windows : l'interface (app/ui, hôte factice) avec les vraies pages du site dans ses iframes
// (relais-site.mjs, donc site/serveur.html du dépôt et les vraies données de <site>).
// Prérequis : Node 22, Playwright et son Chromium, accès à <site> (SITE=https://<site>, passé à relais-site.mjs).
//
//   node app/src/mesures/mesurer-interface.mjs [--duree=60] [--scenarios=libre,enligne] [--sans-site]
//
// Pour chaque scénario (une fenêtre neuve, sans cache) : poids de ce qui est chargé (par provenance
// et par type, brut et compressé), temps jusqu'à la page du serveur affichée et jusqu'au calme réseau,
// puis --duree secondes sans toucher à rien : requêtes et processeur au repos. Mémoire : nœuds et
// images de chaque page, et mémoire réelle (PSS) des processus de Chromium sous Linux.
// Résultat : tableau à l'écran et app/mesures/interface-<date>.json (hors dépôt) ; la mesure
// précédente du même dossier est comparée. La mesure sous Windows (vraie appli, C#, WebView2,
// serveur de jeu) : mesurer-appli.ps1, à côté.
import { spawn } from "node:child_process";
import { createRequire } from "node:module";
import { readFileSync, readdirSync, writeFileSync, mkdirSync, existsSync, statSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { gzipSync, brotliCompressSync } from "node:zlib";
const { chromium } = createRequire(import.meta.url)("playwright");

const depot = join(dirname(fileURLToPath(import.meta.url)), "..", "..", "..");
const arg = (nom, defaut) => {
  const a = process.argv.find((x) => x.startsWith("--" + nom + "=") || x === "--" + nom);
  return a ? (a.includes("=") ? a.split("=")[1] : true) : defaut;
};
const DUREE = Number(arg("duree", 60));
const SCENARIOS = String(arg("scenarios", "libre,enligne")).split(",");
const SANS_SITE = !!arg("sans-site", false);
// Le site sur 127.0.0.1 : un autre « site » que l'appli (localhost), donc ses pages dans un autre
// processus, comme <site> à côté de https://appli.survie dans WebView2.
const APPLI = "http://localhost:8137", SITE = "http://127.0.0.1:8138";
const Ko = (o) => (o / 1024).toFixed(o < 10240 ? 1 : 0) + " Ko";
const Mo = (o) => (o / 1048576).toFixed(1) + " Mo";
const attendre = (ms) => new Promise((ok) => setTimeout(ok, ms));

// ------------------------------------------------------------ serveurs locaux
const enfants = [];
async function lancer(script, port) {
  const libre = await fetch("http://localhost:" + port + "/").then(() => false, () => true);
  if (!libre) return;   // déjà lancé à la main : on s'en sert
  const p = spawn(process.execPath, [join(depot, "app/src/navigateur", script), String(port)], { stdio: ["ignore", "pipe", "inherit"] });
  enfants.push(p);
  await new Promise((ok) => p.stdout.once("data", ok));
}
await lancer("servir.mjs", 8137);
if (!SANS_SITE) await lancer("relais-site.mjs", 8138);
const finir = () => enfants.forEach((p) => p.kill());
process.on("exit", finir);

// ------------------------------------------------------------ poids sur le disque
function poidsFichier(chemin) {
  const c = readFileSync(chemin);
  return { brut: c.length, gzip: gzipSync(c, { level: 9 }).length, br: brotliCompressSync(c).length };
}
const fichiers = {};
for (const f of ["app/ui/index.html", "site/serveur.html", "site/utilitaire.html", "site/index.html"])
  fichiers[f] = poidsFichier(join(depot, f));
const dossierJeux = join(depot, "app/ui/jeux");
fichiers["app/ui/jeux/*"] = { brut: readdirSync(dossierJeux).reduce((t, f) => t + statSync(join(dossierJeux, f)).size, 0) };
// Part du HTML de l'appli : styles, scripts, reste (balises, SVG).
function parts(chemin) {
  const t = readFileSync(join(depot, chemin), "utf8");
  const somme = (re) => [...t.matchAll(re)].reduce((s, m) => s + Buffer.byteLength(m[0]), 0);
  const css = somme(/<style[\s\S]*?<\/style>/g), js = somme(/<script[\s\S]*?<\/script>/g), svg = somme(/<svg[\s\S]*?<\/svg>/g);
  return { css, js, svg, reste: Buffer.byteLength(t) - css - js - svg };
}

// ------------------------------------------------------------ processus de Chromium (Linux)
function descendants(racine) {
  if (!existsSync("/proc/self/smaps_rollup")) return [];
  const parents = new Map();
  for (const d of readdirSync("/proc")) {
    if (!/^\d+$/.test(d)) continue;
    try { parents.set(Number(d), Number(readFileSync("/proc/" + d + "/stat", "utf8").replace(/^.*\) /, "").split(" ")[1])); } catch {}
  }
  const res = [], file = [racine];
  while (file.length) {
    const p = file.shift();
    for (const [pid, pp] of parents) if (pp === p) { res.push(pid); file.push(pid); }
  }
  return res;
}
function memoireChromium() {
  const parType = {};
  for (const pid of descendants(process.pid)) {
    try {
      const cmd = readFileSync("/proc/" + pid + "/cmdline", "utf8");
      if (!/chrom/i.test(cmd)) continue;
      const type = (cmd.match(/--type=([a-z-]+)/) || [, "navigateur"])[1];
      const pss = Number((readFileSync("/proc/" + pid + "/smaps_rollup", "utf8").match(/^Pss:\s+(\d+)/m) || [, 0])[1]) * 1024;
      parType[type] = parType[type] || { processus: 0, pss: 0 };
      parType[type].processus++; parType[type].pss += pss;
    } catch {}
  }
  return parType;
}

// ------------------------------------------------------------ un scénario
const navigateur = await chromium.launch({ args: ["--site-per-process"] });
const cdpNav = await navigateur.newBrowserCDPSession();
// Temps processeur (secondes) de chaque processus de Chromium, par sorte (renderer, GPU…).
async function tempsProcesseur() {
  const { processInfo } = await cdpNav.send("SystemInfo.getProcessInfo");
  return processInfo.map((p) => ({ id: p.id, sorte: p.type === "renderer" ? "pages" : p.type === "GPU" ? "GPU" : "navigateur", t: p.cpuTime }));
}
// Écart par processus (un processus fermé entre-temps ne fait pas baisser la somme), en secondes.
function ecartS(a, b) {
  const avant = new Map(a.map((p) => [p.id, p.t])), res = { total: 0 };
  for (const p of b) { const d = p.t - (avant.get(p.id) || 0); res[p.sorte] = (res[p.sorte] || 0) + d; res.total += d; }
  return res;
}
const ecartProcesseur = (a, b, duree) => Object.fromEntries(Object.entries(ecartS(a, b)).map(([k, v]) => [k, (100 * v) / duree]));

function provenance(url) {
  const u = new URL(url);
  if (u.origin === APPLI) return "appli (disque)";
  if (u.origin === SITE || (process.env.SITE && u.hostname === new URL(process.env.SITE).hostname)) return u.pathname.startsWith("/api/") ? "site : données" : "site : pages";
  if (u.protocol === "data:") return "data:";
  return "ailleurs : " + u.hostname;
}

async function scenario(nom) {
  const contexte = await navigateur.newContext({ viewport: { width: 1280, height: 800 } });
  const page = await contexte.newPage();
  const requetes = [];
  let phase = "chargement", derniere = Date.now();
  contexte.on("requestfinished", async (r) => {
    derniere = Date.now();
    const ligne = { url: r.url(), type: r.resourceType(), phase, prov: provenance(r.url()), brut: 0, compresse: 0 };
    requetes.push(ligne);
    try {
      const corps = await (await r.response()).body();
      ligne.brut = corps.length;
      // Le relais local sert sans compression : le vrai site compresse (brotli) ce qui s'y prête.
      ligne.compresse = /image|font/.test(ligne.type) || corps.length < 1024 ? corps.length : brotliCompressSync(corps).length;
      // Servi par le cache du navigateur : rien n'a traversé le réseau.
      if ((await r.sizes()).responseBodySize <= 0 && corps.length > 0) { ligne.cache = true; ligne.compresse = 0; }
    } catch {}
  });
  contexte.on("requestfailed", (r) => requetes.push({ url: r.url(), type: r.resourceType(), phase, prov: provenance(r.url()), echec: true, brut: 0, compresse: 0 }));

  const cpu0 = await tempsProcesseur(), t0 = Date.now();
  const requete = "/?e=" + nom + (SANS_SITE ? "" : "&origineSite=" + SITE);
  await page.goto(APPLI + requete, { waitUntil: "load" });
  const tCharge = Date.now() - t0;
  await page.waitForSelector("#cadre[data-vue]");
  const tEtat = Date.now() - t0;
  let tPage = null;
  if (!SANS_SITE) {
    try {
      // Page prête et montrée : l'appli pose data-integre="" sur #cadre (« attente » avant).
      await page.waitForFunction(() => { const d = document.getElementById("cadre").dataset; return "integre" in d && d.integre === "" && !!document.getElementById("cadreSite"); }, null, { timeout: 30000 });
      tPage = Date.now() - t0;
    } catch {}
  }
  // Calme réseau : 8 s sans nouvelle requête (au plus 90 s) ; l'appli précharge les autres pages
  // une à une après la première, à 1 ou 1,5 s d'écart.
  while (Date.now() - derniere < 8000 && Date.now() - t0 < 90000) await attendre(250);
  const tCalme = derniere - t0;   // dernière requête du chargement
  const cpuChargement = ecartS(cpu0, await tempsProcesseur()).total;

  // Repos : on ne touche à rien.
  phase = "repos";
  const cpu1 = await tempsProcesseur(), r0 = Date.now();
  await attendre(DUREE * 1000);
  const dureeRepos = (Date.now() - r0) / 1000, cpuRepos = ecartProcesseur(cpu1, await tempsProcesseur(), dureeRepos);

  // Mémoire de chaque page (l'appli et ses iframes) : nœuds du DOM et images.
  const pages = [];
  for (const f of page.frames()) {
    try {
      pages.push(await f.evaluate(() => ({
        url: location.href.replace(/\?.*$/, ""),
        noeuds: document.getElementsByTagName("*").length, images: document.images.length,
      })));
    } catch {}
  }
  const processus = memoireChromium();

  // Ouverture suivante : même profil, donc avec le cache du navigateur (comme l'appli rouverte).
  phase = "reouverture";
  const page2 = await contexte.newPage();
  await page.close();
  derniere = Date.now();
  const t1 = Date.now();
  await page2.goto(APPLI + requete, { waitUntil: "load" });
  while (Date.now() - derniere < 3000 && Date.now() - t1 < 60000) await attendre(250);
  await contexte.close();

  const somme = (liste, cle) => liste.reduce((t, x) => t + (x[cle] || 0), 0);
  const grouper = (liste, cle) => {
    const g = {};
    for (const r of liste) { g[r[cle]] = g[r[cle]] || { requetes: 0, brut: 0, compresse: 0 }; g[r[cle]].requetes++; g[r[cle]].brut += r.brut; g[r[cle]].compresse += r.compresse; }
    return g;
  };
  const charge = requetes.filter((r) => r.phase === "chargement"), repos = requetes.filter((r) => r.phase === "repos");
  return {
    scenario: nom,
    temps: { chargementMs: tCharge, etatMs: tEtat, pageServeurMs: tPage, calmeMs: tCalme },
    chargement: { requetes: charge.length, echecs: charge.filter((r) => r.echec).length, brut: somme(charge, "brut"), compresse: somme(charge, "compresse"),
      parProvenance: grouper(charge, "prov"), parType: grouper(charge, "type"), processeurS: cpuChargement },
    repos: { dureeS: dureeRepos, requetes: repos.length, brut: somme(repos, "brut"), compresse: somme(repos, "compresse"),
      parUrl: grouper(repos.map((r) => ({ ...r, court: r.url.replace(/^https?:\/\/[^/]+/, "").replace(/\?.*$/, "") })), "court"),
      processeurPct: cpuRepos.total, processeurParSorte: cpuRepos },
    reouverture: (() => { const r = requetes.filter((x) => x.phase === "reouverture"); return { requetes: r.length, depuisCache: r.filter((x) => x.cache).length, brut: somme(r, "brut"), compresse: somme(r, "compresse"), parProvenance: grouper(r, "prov") }; })(),
    pages, processus,
    plusGros: [...charge].sort((a, b) => b.brut - a.brut).slice(0, 8).map((r) => ({ url: r.url.replace(/\?.*$/, ""), brut: r.brut, compresse: r.compresse })),
  };
}

// ------------------------------------------------------------ rapport
const resultat = { date: new Date().toISOString(), commit: "", dureeRepos: DUREE, fichiers, partsAppli: parts("app/ui/index.html"), partsPage: parts("site/serveur.html"), scenarios: [] };
try { resultat.commit = (await import("node:child_process")).execSync("git rev-parse --short HEAD", { cwd: depot }).toString().trim(); } catch {}
for (const s of SCENARIOS) resultat.scenarios.push(await scenario(s));
await navigateur.close();

const dossier = join(depot, "app", "mesures");
mkdirSync(dossier, { recursive: true });
const anciens = readdirSync(dossier).filter((f) => /^interface-.*\.json$/.test(f)).sort();
const avant = anciens.length ? JSON.parse(readFileSync(join(dossier, anciens.at(-1)), "utf8")) : null;
const fichier = join(dossier, "interface-" + resultat.date.replace(/[:.]/g, "-").slice(0, 19) + ".json");
writeFileSync(fichier, JSON.stringify(resultat, null, 1));

const ecart = (v, a, f) => (a == null || a === v ? "" : "  (avant " + f(a) + ")");
console.log("\n== Poids des fichiers (brut / gzip / brotli)");
for (const [f, p] of Object.entries(fichiers)) console.log("  " + f.padEnd(24) + Ko(p.brut).padStart(9) + (p.gzip ? " / " + Ko(p.gzip) + " / " + Ko(p.br) : "") + ecart(p.brut, avant && avant.fichiers[f] && avant.fichiers[f].brut, Ko));
for (const [nom, p] of [["app/ui/index.html", resultat.partsAppli], ["site/serveur.html", resultat.partsPage]])
  console.log("  " + nom + " : scripts " + Ko(p.js) + ", styles " + Ko(p.css) + ", icônes SVG " + Ko(p.svg) + ", reste " + Ko(p.reste));
for (const s of resultat.scenarios) {
  const a = avant && avant.scenarios.find((x) => x.scenario === s.scenario);
  console.log("\n== Scénario « " + s.scenario + " » (fenêtre 1280 × 800, sans cache)");
  console.log("  Temps : chargé " + s.temps.chargementMs + " ms, état affiché " + s.temps.etatMs + " ms"
    + (s.temps.pageServeurMs != null ? ", page du serveur affichée " + s.temps.pageServeurMs + " ms" : "") + ", calme réseau " + s.temps.calmeMs + " ms"
    + ecart(s.temps.calmeMs, a && a.temps.calmeMs, (x) => x + " ms"));
  console.log("  Chargé : " + s.chargement.requetes + " requêtes, " + Mo(s.chargement.brut) + " brut, ~" + Mo(s.chargement.compresse) + " sur le réseau"
    + (s.chargement.echecs ? ", " + s.chargement.echecs + " en échec" : "") + ecart(s.chargement.compresse, a && a.chargement.compresse, Mo)
    + ", processeur " + s.chargement.processeurS.toFixed(2) + " s");
  for (const [p, g] of Object.entries(s.chargement.parProvenance).sort((x, y) => y[1].brut - x[1].brut))
    console.log("    " + p.padEnd(34) + String(g.requetes).padStart(4) + " req." + Ko(g.brut).padStart(10) + " brut" + Ko(g.compresse).padStart(10) + " réseau");
  console.log("  Plus gros : " + s.plusGros.slice(0, 5).map((r) => r.url.replace(/^https?:\/\/[^/]+/, "") + " " + Ko(r.brut)).join(", "));
  console.log("  Réouverture (cache) : " + s.reouverture.requetes + " requêtes dont " + s.reouverture.depuisCache + " servies par le cache, ~" + Mo(s.reouverture.compresse) + " sur le réseau"
    + ecart(s.reouverture.compresse, a && a.reouverture && a.reouverture.compresse, Mo));
  console.log("  Repos " + Math.round(s.repos.dureeS) + " s : processeur " + s.repos.processeurPct.toFixed(1) + " % d'un cœur ("
    + Object.entries(s.repos.processeurParSorte).filter(([k]) => k !== "total").map(([k, v]) => k + " " + v.toFixed(1) + " %").join(", ") + "), "
    + s.repos.requetes + " requêtes (" + Ko(s.repos.compresse) + " réseau)" + ecart(s.repos.processeurPct.toFixed(1), a && a.repos.processeurPct.toFixed(1), (x) => x + " %"));
  for (const [u, g] of Object.entries(s.repos.parUrl).sort((x, y) => y[1].requetes - x[1].requetes).slice(0, 6))
    console.log("    " + u.padEnd(40) + String(g.requetes).padStart(4) + " fois" + Ko(g.compresse).padStart(10));
  console.log("  Pages ouvertes : " + s.pages.length + " ; "
    + s.pages.reduce((t, p) => t + p.noeuds, 0) + " nœuds");
  for (const p of s.pages) console.log("    " + p.url.replace(/^https?:\/\//, "").padEnd(40) + String(p.noeuds).padStart(7) + " nœuds" + String(p.images).padStart(5) + " images");
  const pr = Object.entries(s.processus);
  if (pr.length) console.log("  Mémoire réelle de Chromium (PSS) : " + Mo(pr.reduce((t, [, v]) => t + v.pss, 0)) + " ("
    + pr.map(([t, v]) => t + " " + v.processus + " × = " + Mo(v.pss)).join(", ") + ")");
}
console.log("\nRésultat : " + fichier + (avant ? "\nComparé à : " + anciens.at(-1) : ""));
finir();
