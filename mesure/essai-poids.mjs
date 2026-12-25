// La vraie appli, le vrai WebView2 : node essai-poids.mjs <dossier de Cloudex> <ancien> <neuf> <suivante> <sorties>
import { spawn, execFileSync } from "node:child_process"; import { createRequire } from "node:module"; import fs from "node:fs"; import { join } from "node:path";
import { devant } from "./devant.mjs";
const { chromium } = createRequire(process.cwd() + "/x.js")("playwright");
const [dossier, ancien, neuf, suivante, sorties] = process.argv.slice(2), P = 20080, B = "http://127.0.0.1:" + P, dormir = (ms) => new Promise((o) => setTimeout(o, ms));
const e = await devant({ ancien, neuf, suivante }, P);
const code = (await (await fetch("http://127.0.0.1:20002/essai/codes")).json()).essai;
fs.writeFileSync(join(dossier, "app", "connexion.txt"), "url=http://127.0.0.1:20002\r\n");
fs.writeFileSync(join(dossier, "app", "serveurs.json"), JSON.stringify({ dernier: "essai", serveurs: [{ id: "essai", nom: "Essai", code }] }));
let mal = 0; const dire = (nom, ok, d) => { if (!ok) mal++; console.log((ok ? "OK    " : "ECHEC ") + nom + " : " + JSON.stringify(d)); };
const journal = () => { try { return fs.readFileSync(join(dossier, "app", "journal-appli.txt"), "utf8"); } catch { return ""; } };
const tuer = (...o) => { try { execFileSync("taskkill", ["/IM", "Cloudex.exe", ...o], { stdio: "ignore" }); } catch {} };
const vivant = () => execFileSync("tasklist", ["/FI", "IMAGENAME eq Cloudex.exe"]).toString().includes("Cloudex.exe");
let nav = null, p = null, jj = 0;
async function fermer() {
  if (nav) await nav.close().catch(() => {}); nav = null;
  tuer(); for (let i = 0; i < 40 && vivant(); i++) await dormir(250);
  if (vivant()) { console.log("      (fermée de force)"); tuer("/F", "/T"); }
  for (let i = 0; i < 40; i++) { try { await fetch("http://127.0.0.1:9333/json"); await dormir(250); } catch { break; } }
}
const lire = () => p.evaluate(() => { const n = performance.getEntriesByType("navigation")[0], f = performance.getEntriesByName("first-contentful-paint")[0]; return { url: location.pathname, dedans: document.querySelectorAll("[data-m]").length, gardes: document.querySelectorAll('script[src^="/m/"], link[href^="/m/"]').length, cartes: document.querySelectorAll("#cartes > li:not(.squelette)").length, menu: !!document.querySelector(".pl-menu"), fenetre: document.documentElement.classList.contains("pl-fenetre"), dcl: Math.round(n.domContentLoadedEventEnd), fcp: f ? Math.round(f.startTime) : null, cookie: (/cloudex-m=([0-9a-f.]*)/.exec(document.cookie) || [])[1] || "" }; });
// Ouvre l'appli comme une personne, et attend la page du site. sans : la page n'arrivera pas (morceau pendu).
async function ouvrir({ sans = false } = {}) {
  e.demandes.length = 0; jj = journal().length;
  spawn(join(dossier, "Cloudex.exe"), ["--port-vue=9333", "--site-essai=" + P, "--interface=site"], { cwd: dossier, detached: true, stdio: "ignore" }).unref();
  for (let i = 0; i < 240; i++) {
    try { if (!nav) nav = await chromium.connectOverCDP("http://127.0.0.1:9333"); p = nav.contexts().flatMap((c) => c.pages()).find((x) => x.url().startsWith(B)); if (p) break; } catch { nav = null; } await dormir(250); }
  if (!p) throw new Error("pas de page du site ; journal : " + journal().slice(jj));
  if (sans) return null;
  let r = null; for (let i = 0; i < 160; i++) { try { r = await lire(); if (r.cartes && r.menu && r.dcl && r.fcp) break; } catch {} await dormir(250); }
  await dormir(500); return bilan(await lire());
}
const bilan = (r) => ({ ...r, cookie: r.cookie === "f" ? "f" : r.cookie.split(".").filter(Boolean).length + " noms", pages: e.demandes.filter((d) => d.page && /^document$/.test(d.dest)).map((d) => d.chemin + (d.cc ? " (" + d.cc + ")" : "") + " " + Math.round(d.octets / 1024) + " Ko"), m: e.demandes.filter((d) => d.m).length, local: /Interface locale à la place/.test(journal().slice(jj)) });
const rodee = async () => { for (let i = 0; i < 120; i++) { const c = await p.evaluate(() => [...document.querySelectorAll("[data-m]")].every((x) => document.cookie.includes(x.dataset.m))).catch(() => false); if (c) return true; await dormir(250); } return false; };
const cdp = async (o, a) => (await p.context().newCDPSession(p)).send(o, a);
const vider = () => cdp("Network.clearBrowserCache"), oublier = () => p.evaluate(() => { document.cookie = "cloudex-m=; Path=/; Max-Age=0"; });
try {
  let r = await ouvrir(); console.log("WebView2 : " + nav.version());
  dire("1re ouverture : page entière, dans la fenêtre", r.dedans > 5 && !r.gardes && r.fenetre && !r.local, r);
  dire("ce qu'elle contenait est gardé", await rodee(), { m: e.demandes.filter((d) => d.m).length }); await fermer();
  r = await ouvrir(); dire("appli fermée puis rouverte : page légère, rien repris au réseau", !r.dedans && r.gardes > 5 && r.m === 0 && r.pages.length === 1 && r.cartes > 0 && r.menu && !r.local && r.cookie !== "f", r);
  fs.mkdirSync(sorties, { recursive: true }); await p.screenshot({ path: join(sorties, "legere.png") });
  // Page passant par le ticket (/entrer), comme l'appli reliée à un compte
  e.demandes.length = 0; await p.goto(B + "/entrer#" + "t".repeat(40) + "/essai").catch(() => {}); for (let i = 0; i < 60; i++) { r = await lire().catch(() => ({})); if (r.cartes && r.url === "/essai") break; await dormir(250); } r = bilan(await lire());
  dire("par le ticket (/entrer) : les deux pages légères", r.url === "/essai" && !r.dedans && r.m === 0 && r.cookie !== "f" && !r.local, r);
  e.demandes.length = 0; await p.reload(); await dormir(2500); r = bilan(await lire()); dire("rechargée (F5) : entière", r.dedans > 5 && !r.gardes && /max-age=0|no-cache/.test(r.pages[0]) && !r.local, r);
  for (const panne of ["404", "500", "coupe", "faux"]) {
    await vider(); await fermer(); e.panne = panne; r = await ouvrir();
    dire("morceaux effacés et panne « " + panne + " » : revenue entière d'elle-même", r.dedans > 5 && !r.gardes && r.pages.length === 2 && r.cookie === "f" && r.cartes > 0 && !r.local, r);
    e.panne = ""; await fermer(); r = await ouvrir(); dire("  puis, réseau revenu : entière, sans rien redemander", r.dedans > 5 && r.pages.length === 1 && r.m === 0, { pages: r.pages, m: r.m });
    await oublier(); await fermer(); await ouvrir(); await rodee();
  }
  await vider(); await fermer(); e.panne = "pend"; const t0 = Date.now(); r = await ouvrir();
  dire("morceau qui ne répond jamais : revenue entière en " + Math.round((Date.now() - t0) / 1000) + " s, sans passer par l'interface locale", r.dedans > 5 && !r.gardes && r.pages.length === 2 && r.cookie === "f" && r.cartes > 0 && !r.local, r);
  await fermer(); r = await ouvrir(); dire("  puis rouverte, la panne toujours là : entière tout de suite", r.dedans > 5 && r.pages.length === 1 && r.cartes > 0 && !r.local, r);
  e.panne = ""; await oublier(); await fermer(); await ouvrir(); await rodee();
  // Mise en ligne pendant que la page est ouverte
  e.site = "suivante"; await dormir(1500); r = bilan(await lire()); dire("mise en ligne, page ouverte : elle ne bouge pas", r.cartes > 0 && !r.local, { cartes: r.cartes });
  await fermer(); r = await ouvrir(); dire("rouverte après la mise en ligne : la nouvelle, entière là où elle a changé", r.dedans > 5 && r.cartes > 0 && r.pages.length === 1 && !r.local, r); await rodee();
  await fermer(); r = await ouvrir(); dire("  puis légère", !r.dedans && r.m === 0, r);
  e.site = "ancien"; await fermer(); r = await ouvrir(); dire("retour en arrière du site : l'ancienne page, entière", !r.dedans && !r.gardes && r.cartes > 0 && r.pages.length === 1 && !r.local, r);
  e.site = "suivante"; await fermer(); r = await ouvrir(); dire("puis de nouveau la nouvelle : légère, ses morceaux toujours là", !r.dedans && r.m === 0 && r.cartes > 0, r);
  // Lien lent (400 ms, 50 ko/s) : ouverture de la fenêtre, une fois chacun son tour
  for (let i = 0; i < 6; i++) { await fermer(); r = await ouvrir(); await p.goto(B + "/").catch(() => {}); e.demandes.length = 0; await p.goto(B + "/entrer#" + "t".repeat(40) + "/essai").catch(() => {}); for (let k = 0; k < 60; k++) { r = await lire().catch(() => ({})); if (r.cartes && r.url === "/essai") break; await dormir(250); } r = bilan(await lire()); dire("ticket, tour " + i + " : légère", !r.dedans && r.m === 0 && r.cookie !== "f", { pages: r.pages, cookie: r.cookie }); }
  const t = { ancien: [], suivante: [] }; e.lent = true;
  for (let i = 0; i < 6; i++) for (const s of ["ancien", "suivante"]) { e.site = s; await fermer(); r = await ouvrir(); t[s].push([r.fcp, r.dcl]); if (s === "suivante" && r.dedans) dire("mesure : pas légère", false, r); }
  const med = (l) => l.sort((a, b) => a - b)[l.length >> 1]; for (const s in t) console.log("LENT " + s + " : 1er affichage " + med(t[s].map((x) => x[0])) + " ms, page prête " + med(t[s].map((x) => x[1])) + " ms ; " + JSON.stringify(t[s]));
} catch (x) { mal++; console.log("ECHEC " + x.stack + "\n" + journal().slice(-3000)); if (p) await p.screenshot({ path: join(sorties, "echec.png") }).catch(() => {}); }
await fermer(); console.log(mal ? mal + " échec(s)" : "== Tout est bon"); process.exit(mal ? 1 : 0);
