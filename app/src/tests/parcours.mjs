// Les parcours de Cloudex, faits comme une personne, dans un vrai navigateur, sur les vrais Workers et un faux PC (faux-cloudex.mjs).
// Deux usages :
//   node app/src/tests/parcours.mjs .                        ils vont au bout, sans erreur ni texte cassé (CI)
//   node app/src/tests/parcours.mjs . --avant origin/main    et leurs écrans, avant et après la branche, à REGARDER avant la PR
// --sortie <dossier> : où les écrire (sinon /tmp/parcours) ; seul, tous les écrans d'aujourd'hui. CAS=<mot> : un seul parcours.
// NAVIGATEUR=firefox : les mêmes dans Firefox (npx playwright install firefox) ; la CI le fait après une fusion.
// Prérequis : npm install --no-save playwright miniflare@4.20260730.0 (Chromium de Playwright).
// Une page ajoutée au menu ou à « Mon compte » est visitée toute seule ; un nouveau parcours s'ajoute dans PARCOURS.
import { execFileSync, fork, spawn } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { createRequire } from "node:module";
import { availableParallelism, tmpdir } from "node:os";
import { connect } from "node:net";
import { dirname, join, resolve } from "node:path";
import { attendre, jusqua, suivre } from "./attente.mjs";
import { FauxPc, installation, SITE } from "./faux-cloudex.mjs";
import { fauxSite } from "./faux-site.mjs";

const { chromium, firefox } = createRequire(import.meta.url)("playwright"), FIREFOX = process.env.NAVIGATEUR === "firefox";
// Ce que le faux PC répond, page par page : une page qui lit mal sa réponse s'afficherait vide, sans erreur.
const LISTES = { Joueurs: "Mae", Sauvegardes: /Lina/, Plugins: "Simple Voice Chat" };
const NOMS = { bande: "La bande", survie: "Survie", pvp: "Duels", chezlina: "Chez Lina", pal: "Palpagos", palpagos: "Palpagos" };
const PC = { width: 1280, height: 860 }, TEL = { width: 390, height: 844 };

// ---------- les parcours ----------
const arrivee = (p, texte) => p.locator("dialog[open]", { hasText: texte }).waitFor(), bouton = (p, texte) => p.locator("dialog[open]").last().getByRole("button", { name: texte, exact: true });
const enLigne = (p) => p.locator("#etat", { hasText: "En ligne" }).waitFor();
const PARCOURS = {
  async "Créer son serveur et l’héberger"(m) {
    const hote = await m.pc("PC-DE-TOM", "Tom", ["bande"]), p = await m.fenetre(hote);
    await m.voir(p, "sa fenêtre s’ouvre");
    await p.locator("#geNouveau").click(); await p.locator(".ge-trois button").first().waitFor();
    await m.voir(p, "quel serveur créer");
    for (const [i, sorte] of (await p.locator(".ge-trois button b, .ge-trois button span:first-of-type").allTextContents()).entries()) {
      await p.locator(".ge-trois button").nth(i).click(); await p.locator(".ge-trois").waitFor({ state: "hidden" });
      await m.voir(p, "créer, " + sorte);
      await p.getByRole("button", { name: "Changer", exact: true }).click(); await p.locator(".ge-trois button").first().waitFor();
    }
    await p.locator(".ge-trois button").first().click(); await p.locator(".ge-feuille").getByLabel("Nom", { exact: true }).fill("Survie d’été");
    await p.locator(".ge-valide .principal:enabled").click(); await p.waitForURL("**/survie-d-ete*"); await p.locator("dialog[open] .po-lien").waitFor();
    await m.voir(p, "créé, avec le lien des potes");
    await p.keyboard.press("Escape"); await m.heberger(p); await p.locator("#etat", { hasText: "Démarre" }).waitFor();
    await m.voir(p, "ça démarre");
    await enLigne(p); await m.menu(p, "en ligne, ");
    await p.locator("#poInviter").click(); await p.locator("dialog[open] .po-lien").waitFor();
    await m.voir(p, "inviter");
    await p.keyboard.press("Escape"); await p.locator(".ap-poste button:visible", { hasText: "Passer la main" }).click(); await arrivee(p, "Passer la main");
    await m.voir(p, "passer la main");
    await p.keyboard.press("Escape"); await p.locator(".ap-poste button:visible", { hasText: "Arrêter" }).click(); await p.locator("#etat", { hasText: "Éteint" }).waitFor(); await p.locator(".ap-poste button:visible", { hasText: "Héberger" }).waitFor();
    await m.voir(p, "arrêté");
  },
  async "Régler son serveur, page par page"(m) {
    const p = await m.fenetre(await m.pc("PC-DE-TOM", "Tom", ["bande"]));
    await m.menu(p, "", LISTES); await m.monCompte(p);
  },
  async "Les mêmes pages au téléphone"(m) {
    const p = await m.connecte(TEL, await m.pc("PC-DE-TOM", "Tom", ["bande"]));
    await m.menu(p, "", LISTES); await m.monCompte(p);
  },
  async "Un serveur Palworld, page par page"(m) {
    const p = await m.fenetre(await m.pc("PC-DE-TOM", "Tom", ["palpagos"], "palworld"));
    await m.menu(p, "", LISTES); await m.heberger(p); await enLigne(p); await m.menu(p, "en ligne, ");
  },
  async "Il a une invitation, pas Cloudex"(m) {
    const hote = await m.pc("PC-DE-TOM", "Tom", ["bande"]), lien = "/bande#invite/" + hote.serveurs[0].code, tel = await m.ouvrir(TEL, lien);
    await tel.locator("#adresses .adresse:not(.squelette)").first().waitFor();
    await m.voir(tel, "sur son téléphone");
    await tel.locator(".pl-entrer").click(); await m.voir(tel, "sur son téléphone, « Se connecter »");
    const p = await m.ouvrir(PC, lien); await p.locator("#adresses .adresse:not(.squelette)").first().waitFor();
    await m.voir(p, "sur son PC");
    await p.locator("#hebergerHaut").click(); await arrivee(p, "il faut Cloudex");
    await m.voir(p, "il clique sur « Héberger »");
    await bouton(p, "Installer").click(); await arrivee(p, "Installe Cloudex");
    await m.voir(p, "il installe");
    // Installé : « Ouvrir Cloudex » le lance, et Cloudex rouvre la page, connectée.
    const lina = await m.pc("PC-DE-LINA", "Lina", hote.serveurs);
    await bouton(p, "Ouvrir Cloudex").click(); await m.appele(p, "relier/bande");
    await m.voir(p, "il revient, Cloudex s’ouvre");
    const q = await m.connecte(PC, lina, p.context()); await enLigne(q);
    await m.voir(q, "la page se rouvre et le serveur démarre tout seul");
    await p.locator("dialog.po-suite").waitFor(); await m.voir(p, "l’ancien onglet");
    await m.voir(await m.connecte(PC, hote), "chez l’autre, pendant ce temps");
  },
  async "Il a une invitation et déjà Cloudex"(m) {
    const hote = await m.pc("PC-DE-TOM", "Tom", ["bande"]), lina = await m.pc("PC-DE-LINA", "Lina", ["chezlina"]), p = await m.connecte(PC, lina);
    lina.invitations = hote.serveurs;
    await p.goto(SITE + "/bande#invite/" + hote.serveurs[0].code); await p.locator("#poAjouter").waitFor();
    await m.voir(p, "connecté, il ouvre le lien");
    await p.locator("#poAjouter").click(); await p.locator(".pl-pages button").first().waitFor();
    await m.voir(p, "ajouté à ses serveurs");
    await m.voir(await m.ouvrir(PC, "/", { contexte: p.context() }), "ses serveurs");
    const q = await m.ouvrir(PC, "/bande"); await q.locator(".pl-entrer").click(); await m.appele(q, "relier/bande");
    await m.voir(q, "dans un autre navigateur, il se connecte");
  },
  async "Il avait Cloudex, il ne l’a plus"(m) {
    const hote = await m.pc("PC-DE-TOM", "Tom", ["bande"]), p = await m.connecte(PC, hote, null, true);
    hote.fermer(); await p.reload(); await p.locator(".pl-pages button").nth(3).waitFor(); await m.heberger(p); await m.appele(p, "fond/bande");
    await m.voir(p, "il clique sur « Héberger »");
    await p.clock.runFor(27000); await arrivee(p, "Cloudex ne répond pas");
    await m.voir(p, "rien ne répond");
    await p.getByRole("button", { name: "Pas installé sur ce PC ?" }).click(); await arrivee(p, "dans Cloudex");
    await m.voir(p, "il le réinstalle");
    const neuf = await m.ouvrir(PC, "/bande", { horloge: true }); await neuf.locator(".pl-entrer").click(); await neuf.clock.runFor(27000); await neuf.locator("dialog[open] input").waitFor();
    await m.voir(neuf, "sur un PC neuf, rien ne répond : la phrase");
    await neuf.locator("dialog[open] input").fill("pas la bonne phrase"); await neuf.keyboard.press("Enter"); await neuf.locator("dialog[open] [role=alert]", { hasText: /./ }).waitFor();
    await m.voir(neuf, "une phrase fausse");
    await hote.ouvrir(); await neuf.locator("dialog[open] input").fill(hote.phrase); await neuf.keyboard.press("Enter"); await neuf.locator(".pl-pages button").first().waitFor();
    await m.voir(neuf, "la bonne phrase");
  },
  async "Cloudex est fermé, il revient plus tard"(m) {
    const hote = await m.pc("PC-DE-TOM", "Tom", ["bande"]), p = await m.connecte(PC, hote), tel = await m.connecte(TEL, hote);
    hote.fermer(); await p.reload(); await m.menu(p, "", Object.fromEntries(["Joueurs", "Réglages", "Sauvegardes", "Plugins"].map((n) => [n, /Cloudex s.ouvre/]))); await m.monCompte(p);
    await p.locator(".pl-pages button").first().click(); await p.locator("#poInviter").click(); await p.locator("dialog[open] .po-lien").waitFor();
    await m.voir(p, "inviter");
    await p.keyboard.press("Escape"); await p.locator("#geNouveau").click(); await p.locator(".ge-feuille .po-reveil").waitFor();
    await m.voir(p, "nouveau serveur, Cloudex s’ouvre");
    await hote.ouvrir(); await p.locator(".ge-trois button").first().waitFor();
    await m.voir(p, "nouveau serveur, Cloudex est là");
    hote.fermer(); await tel.reload(); await m.menu(tel, "téléphone, "); await m.heberger(tel); await arrivee(tel, "Cloudex est fermé");
    await m.voir(tel, "téléphone, « Héberger », Cloudex fermé");
    for (const [raison, titre, ou] of [["extinction", "Ton PC est éteint", "PC éteint"], ["", "Ton PC ne répond plus", "PC coupé net"]]) {
      await hote.ouvrir(); hote.fermer(raison); await tel.reload(); await m.heberger(tel); await arrivee(tel, titre);
      await m.voir(tel, "téléphone, « Héberger », " + ou);
    }
  },
  async "Il arrive sans invitation, ou avec une vieille"(m) {
    const hote = await m.pc("PC-DE-TOM", "Tom", ["bande"]);
    for (const [ou, taille] of [["", PC], ["téléphone, ", TEL]]) {
      await m.voir(await m.ouvrir(taille, "/"), ou + "l’accueil");
      const p = await m.ouvrir(taille, "/bande"); await m.voir(p, ou + "la page du serveur");
      const voir = p.locator("#voirAdresse:visible");
      if (await voir.count()) { await voir.click(); await m.voir(p, ou + "« Voir l’adresse »"); }
      const v = await m.ouvrir(taille, "/bande#invite/AAAA-BBBB-CCCC"); await v.locator(".pl-mot").waitFor();
      await m.voir(v, ou + "une invitation qui ne marche plus");
      await m.voir(await m.ouvrir(taille, "/nexiste-pas"), ou + "un serveur qui n’existe pas");
      await m.voir(await m.ouvrir(taille, "/entrer#" + "a".repeat(64) + "." + "b".repeat(64) + "/bande"), ou + "un lien de connexion périmé");
    }
  },
  async "Un pote héberge déjà"(m) {
    const hote = await m.pc("PC-DE-TOM", "Tom", ["bande"]), lina = await m.pc("PC-DE-LINA", "Lina", hote.serveurs), q = await m.connecte(PC, hote);
    await m.heberger(q); await enLigne(q);
    const p = await m.fenetre(lina); await enLigne(p);
    await m.menu(p); await m.monCompte(p);
    hote.change({ passage: { moi: true } }); await hote.signaler({ passage: true });
    await m.voir(q, "l’hôte propose la main");
    const tel = await m.ouvrir(TEL, "/bande"); await enLigne(tel); await m.voir(tel, "un visiteur, au téléphone");
  },
  async "Regarder le monde et les joueurs"(m) {
    await m.pc("PC-DE-TOM", "Tom", ["survie", "pvp"]); await m.pc("PC-DE-LINA", "Lina", ["pal"], "palworld");
    for (const [ou, taille] of [["", PC], ["téléphone, ", TEL]]) for (const id of ["survie", "pal", "pvp"]) {
      const p = await m.ouvrir(taille, "/" + id, { monde: id });
      await p.locator(id === "pvp" ? "#listeCombats .duel" : "#tableauJoueurs li:not(.squelette)").first().waitFor();
      await m.voir(p, ou + id + ", la page entière", true);
      await p.locator(id === "pvp" ? "#rangsPvp a" : "#tableauJoueurs a").first().click(); await attendre(p);
      await m.voir(p, ou + id + ", la fiche d’un joueur", true);
    }
  },
  // Seule partie de l'appli que le site ne montre pas : son premier accueil (app/ui, faux hôte de navigateur/).
  async "Premier lancement de Cloudex"(m) {
    for (const [ou, taille] of [["", { width: 1000, height: 760 }], ["fenêtre étroite, ", { width: 420, height: 760 }]]) {
      const p = await m.locale(taille, "?vide"); await p.locator("#btnRejoindreDes").waitFor();
      await m.voir(p, ou + "l’accueil");
      for (const [id, nom] of [["#btnRejoindreDes", "rejoindre des potes"], ["#btnRetrouver", "retrouver mes serveurs"]]) {
        const q = await m.locale(taille, "?vide"); await q.locator(id).click(); await m.voir(q, ou + nom);
      }
      await m.voir(await m.locale(taille, "?vide&invitation"), ou + "téléchargé depuis une invitation");
      const c = await m.locale(taille, "?installer"); await m.voir(c, ou + "Cloudex tout neuf");
    }
  },
};

// ---------- ce qu'un parcours sait faire ----------
// Tout ce qui change d'un passage à l'autre sans que le code y soit pour rien : codes tirés au sort et heures.
const figer = () => {
  const net = (t) => t.replace(/\b[A-Z0-9]{4}-[A-Z0-9]{4}-[A-Z0-9]{4}\b/g, "ABCD-EFGH-JKMN").replace(/\b\d{1,2}(:| ?h ?)\d{2}\b/g, "12$100").replace(/\bil y a (moins d.une|\d+) (min|s|seconde|minute)s?\b/gi, "à l’instant").replace(/\d+ s\b/g, "0 s");
  window.__avant = [];
  for (const n = document.createTreeWalker(document.documentElement, NodeFilter.SHOW_TEXT); n.nextNode();) { const x = n.currentNode, t = net(x.data); if (t !== x.data && !/^(STYLE|SCRIPT)$/.test(x.parentNode.tagName)) { window.__avant.push([x, x.data]); x.data = t; } }
};
const defiger = () => { for (const [n, t] of window.__avant) n.data = t; };
const STYLE_FIXE = '.po-qr path { d: path("M4 4h7v7h-7zM4 34h7v7h-7zM34 4h7v7h-7zM16 16h12v12h-12z"); } .maj, .apparait { animation: none; }';
const TEXTE_CASSE = /\bundefined\b|\bNaN\b|\[object |\bnull\b|\{\{/;

let fait = "départ";
async function jouer(depot, nom, sortie, images) {
  const cloud = await installation(depot, (r) => dehors(r.url, images)), faux = fauxSite(depot), erreurs = [], ecrans = [], mots = [];
  await new Promise((ok) => faux.serveur.listen(0, "127.0.0.1", ok));
  const porte = createServer().on("connect", (r, de) => {   // *.workers.dev mène ici, le reste nulle part
    const vers = connect(/\.workers\.dev:443$/.test(r.url) ? cloud.port : 9, "127.0.0.1", () => { de.write("HTTP/1.1 200 OK\r\n\r\n"); de.pipe(vers).pipe(de); });
    vers.on("error", () => de.destroy()); de.on("error", () => vers.destroy());
  });
  await new Promise((ok) => porte.listen(0, "127.0.0.1", ok));
  const nav = await (FIREFOX ? firefox : chromium).launch({ proxy: { server: "http://127.0.0.1:" + porte.address().port, bypass: "localhost" } });
  const pages = [];
  let locale = null, derniere = null;
  const m = {
    // Un PC et ses serveurs : créés (« ids »), ou ceux d'un autre (déjà là).
    async pc(nomPc, pseudo, ids, jeu = "minecraft") {
      const pc = new FauxPc(cloud, nomPc, pseudo, typeof ids[0] === "string");
      for (const id of ids) pc.serveurs.push(typeof id !== "string" ? id : { jeu, ...await cloud.admin("/admin/serveur", { id, nom: NOMS[id], jeu: jeu === "minecraft" ? undefined : jeu, genre: id === "pvp" ? "pvp" : undefined, nouveau: true, adresses: { [jeu === "minecraft" ? "java" : jeu]: id + ".potes.dedyn.io" } }) });
      await pc.relier();
      return pc;
    },
    // Une page. « monde » : les stats, la carte et les fiches de faux-site.mjs, car aucun vrai monde n'est envoyé ici.
    // « horloge » : celle de Playwright, pour passer d'un coup les 25 s où Cloudex ne répond pas. « contexte » : le même navigateur.
    async ouvrir(taille, chemin, { monde, fenetre, horloge, contexte, origine = SITE } = {}) {
      const tel = taille === TEL, c = contexte || await nav.newContext({ ignoreHTTPSErrors: true, viewport: taille, ...(FIREFOX ? {} : { isMobile: tel }), hasTouch: tel, locale: "fr-FR", timezoneId: "Europe/Paris", reducedMotion: "reduce" });
      if (!contexte) {
        c.setDefaultTimeout(15000);
        if (fenetre) await c.addInitScript(() => { window.chrome = window.chrome || {}; window.chrome.webview = { postMessage() {}, addEventListener() {} }; });
        await c.route((u) => u.origin !== origine, async (r) => { if (/\.zip$/.test(r.request().url())) return r.fulfill({ status: 204 }); const x = r.request().method() === "GET" && await dehors(r.request().url(), images); return x && x.ok ? r.fulfill({ status: 200, headers: { "content-type": x.headers.get("content-type") || "", "access-control-allow-origin": "*" }, body: Buffer.from(await x.arrayBuffer()) }) : r.abort(); });
        if (monde) await c.route(/\/api\/(serveur|joueurs?|progres|carte|tuile)\?/, async (r) => { const u = new URL(r.request().url()), x = await fetch("http://127.0.0.1:" + faux.serveur.address().port + u.pathname + u.search.replace(/\bid=[^&]*/, "id=" + monde)); return r.fulfill({ status: x.status, contentType: x.headers.get("content-type"), body: Buffer.from(await x.arrayBuffer()) }); });
      }
      const p = suivre(await c.newPage());
      p.on("pageerror", (e) => erreurs.push("après « " + fait + " », erreur dans la page : " + e.message + " " + (e.stack || "").split("\n").slice(1, 3).map((l) => l.trim()).join(" ")));
      p.on("console", (t) => { if (/Content.Security.Policy/.test(t.text()) && !/connect-src/.test(t.text())) erreurs.push("après « " + fait + " » : " + t.text().slice(0, 200)); });
      pages.push(p); p.appels = [];
      // Un lien cloudex: n'ouvre rien ici : Firefox ne le dit que dans la console, Chromium par ses outils.
      if (FIREFOX) p.on("console", (t) => { const u = /Prevented navigation to .(cloudex:[^\s”"]*)/.exec(t.text()); if (u) p.appels.push(u[1]); });
      else { const cdp = await c.newCDPSession(p); await cdp.send("Page.enable"); cdp.on("Page.frameRequestedNavigation", (e) => { if (e.url.startsWith("cloudex:")) p.appels.push(e.url); }); }
      if (horloge) await p.clock.install();
      await p.goto(origine + chemin); await attendre(p);
      return p;
    },
    // La page a demandé à Windows d'ouvrir Cloudex : « cloudex://<quoi> ».
    async appele(p, quoi) { if (!await jusqua(() => p.appels.some((u) => u.startsWith("cloudex://" + quoi)))) throw new Error("la page n'a pas appelé cloudex://" + quoi + ", mais : " + p.appels.join(", ")); },
    async connecte(taille, pc, contexte, horloge) { const p = await m.ouvrir(taille, "/entrer#" + await pc.ticket() + "/" + pc.serveurs[0].id, { contexte, horloge }); await p.locator(".pl-pages button").nth(3).waitFor(); return p; },
    async locale(taille, requete) {
      if (!locale) { const e = spawn(process.execPath, [depot + "/app/src/navigateur/servir.mjs", "0"], { stdio: ["ignore", "pipe", "inherit"] }); locale = { e, port: await new Promise((ok, non) => { e.once("exit", (c) => non(new Error("servir.mjs s'est arrêté (" + c + ")"))); e.stdout.once("data", (d) => ok(/:(\d+)\//.exec(d)[1])); }) }; }
      return m.ouvrir(taille, "/" + requete, { origine: "http://localhost:" + locale.port });
    },
    async fenetre(pc) { const p = await m.ouvrir({ width: 1100, height: 760 }, "/entrer?appli#" + await pc.ticket() + "/" + pc.serveurs[0].id, { fenetre: true }); await p.locator(".pl-pages button").first().waitFor(); return p; },
    // Un bouton arrivé depuis moins de GARDE_CLIC (serveur.html) ignore le clic.
    async heberger(p) {
      await p.waitForFunction(() => [...document.querySelectorAll(".ap-poste button")].some((b) => b.offsetWidth && /Héberger/.test(b.textContent) && performance.now() - b.depuis >= 600));
      await p.locator(".ap-poste button:visible", { hasText: "Héberger" }).click();
    },
    // L'écran, ce qu'une machine voit d'anormal dedans, et son image.
    async voir(p, titre, entiere) {
      fait = titre; derniere = p; await attendre(p);
      const vu = await p.evaluate(() => ({ texte: document.body.innerText, deborde: document.documentElement.scrollWidth - document.documentElement.clientWidth }));
      if (TEXTE_CASSE.test(vu.texte)) erreurs.push("« " + titre + " » affiche « " + vu.texte.match(new RegExp(".{0,40}(" + TEXTE_CASSE.source + ").{0,40}"))[0] + " »");
      if (vu.deborde > 0) erreurs.push("« " + titre + " » dépasse de " + vu.deborde + " px sur le côté");
      if (!sortie) return void ecrans.push(titre);
      // Sinon une image encore en décodage manque à un passage et pas à l'autre.
      if (entiere) { await p.evaluate(() => { for (const i of document.images) { i.loading = "eager"; i.decoding = "sync"; } }); await attendre(p); await p.evaluate(() => Promise.all([...document.images].map((i) => i.decode().catch(() => {})))); }
      await p.evaluate(figer);
      const texte = await p.evaluate(() => (([...document.querySelectorAll("dialog[open]")].pop() || document.body).innerText));
      await p.screenshot({ path: join(sortie, String(ecrans.length + 1).padStart(2, "0") + ".png"), animations: "disabled", caret: "hide", fullPage: !!entiere, style: STYLE_FIXE });
      ecrans.push(titre); mots.push(texte);   // une fois l'image écrite : parcours-images.mjs la relit
      await p.evaluate(defiger);
    },
    // Toutes les pages du menu, telles qu'elles sont là.
    async menu(p, prefixe = "", attendu = {}) {
      await p.locator(".pl-pages button").nth(1).waitFor(); await attendre(p);
      const noms = await p.locator(".pl-pages button:not(.pl-plus), .pl-suite button").allTextContents(), tel = p.viewportSize().width < 760;
      for (const nom of [...new Set(noms)]) {
        const b = p.locator(".pl-pages button:not(.pl-plus), .pl-suite button", { hasText: new RegExp("^" + nom + "$") }).first();
        if (tel && !(await b.isVisible())) { await p.locator(".pl-plus").click(); if (!ecrans.includes(prefixe + "« Plus »")) await m.voir(p, prefixe + "« Plus »"); }
        await b.click();
        for (const t of [].concat(attendu[nom] || [])) await p.getByText(t).filter({ visible: true }).first().waitFor().catch(() => { throw new Error("« " + prefixe + nom + " » ne montre pas « " + t + " »"); });
        await m.voir(p, prefixe + nom);
      }
      await p.locator(".pl-pages button").first().click();
    },
    // « Mon compte », puis chacune de ses lignes.
    async monCompte(p) {
      const ouvrir = async () => { const b = p.locator(".pl-compte"); if (!(await b.isVisible())) await p.locator("#mesServeursBouton, [popovertarget=mesServeursListe], [aria-controls=mesServeursListe]").first().click(); await b.click(); await p.locator("dialog[open]").waitFor(); };
      const lignes = p.locator("dialog[open] .po-lignes button"), fermer = async () => { for (let i = 0; i < 4 && await p.locator("dialog[open]").count(); i++) { await p.keyboard.press("Escape"); await attendre(p); } };
      await ouvrir(); await m.voir(p, "Mon compte");
      for (const nom of await lignes.locator("span:first-of-type").allTextContents()) {
        await lignes.filter({ hasText: nom }).first().click(); await m.voir(p, "Mon compte, " + nom);
        await fermer(); await ouvrir();
      }
      await fermer();
    },
  };
  try { await PARCOURS[nom](m); }
  catch (e) {
    erreurs.push("bloqué après « " + fait + " » : " + e.message.replace(/\u001b\[\d+m/g, "").split("\n").filter(Boolean).slice(0, 4).join(" | "));
    if (sortie) for (const [i, p] of pages.entries()) await p.screenshot({ path: join(sortie, "bloque-" + (p === derniere ? "ici" : i) + ".png"), timeout: 3000 }).catch(() => {});
  }
  for (const r of cloud.refus) erreurs.push("le PC a refusé un ordre, " + r);
  if (locale) locale.e.kill();
  await nav.close(); porte.close(); faux.serveur.close(); await cloud.fermer();
  return { ecrans, mots, erreurs };
}

// Images de dehors (wiki, têtes, paldb) : demandées une fois puis gardées, seulement quand on regarde les écrans.
async function dehors(url, cache) {
  const R = createRequire(import.meta.url)("miniflare").Response, absent = () => new R("", { status: 404 });
  if (!cache || !/^https:\/\/(minecraft\.wiki|cdn\.paldb\.cc|mc-heads\.net|assets\.mcasset\.cloud|cdn\.modrinth\.com)\//.test(url)) return absent();
  const f = join(cache, createHash("md5").update(url).digest("hex"));
  if (!existsSync(f + ".type")) {
    mkdirSync(cache, { recursive: true });
    const r = await fetch(url, { headers: { "user-agent": "essai de pages" }, signal: AbortSignal.timeout(8000) }).catch(() => null);
    if (!r) return absent();   // coupure : redemandée la prochaine fois
    const bon = r.ok, prov = f + "." + process.pid + Math.random();
    writeFileSync(prov, bon ? Buffer.from(await r.arrayBuffer()) : ""); renameSync(prov, f);
    writeFileSync(prov, bon ? r.headers.get("content-type") || "image/png" : ""); renameSync(prov, f + ".type");
  }
  const type = readFileSync(f + ".type", "utf8");
  return type ? new R(readFileSync(f), { headers: { "content-type": type } }) : absent();
}

// ---------- un parcours par processus ----------
if (process.send) {
  // Trois fois le plus long : bloqué, il échoue ici au lieu de retenir la CI.
  setTimeout(() => process.send({ ecrans: [], mots: [], erreurs: ["pas fini en 60 s, arrivé à « " + fait + " »"] }, () => process.exit(1)), 60000);
  process.once("message", async ({ depot, nom, sortie, images }) => { process.send(await jouer(depot, nom, sortie, images).catch((e) => ({ ecrans: [], mots: [], erreurs: [e.stack] })), () => process.exit(0)); });
} else {
  const args = process.argv.slice(2), option = (n) => { const i = args.indexOf(n); return i < 0 ? null : args.splice(i, 2)[1]; };
  const avant = option("--avant"), voulue = option("--sortie"), sortie = resolve(voulue || "/tmp/parcours"), garder = !!(avant || voulue), depot = resolve(args[0] || "."), mot = (process.env.CAS || "").toLowerCase();
  const noms = Object.keys(PARCOURS).filter((n) => n.toLowerCase().includes(mot));
  if (!noms.length) { console.log("Aucun parcours ne contient « " + process.env.CAS + " »"); process.exit(1); }
  const debut = Date.now(), cotes = [["apres", depot]];
  let copie = null;
  if (avant) {
    const base = execFileSync("git", ["-C", depot, "merge-base", avant, "HEAD"]).toString().trim();
    copie = join(tmpdir(), "parcours-avant-" + process.pid); mkdirSync(copie);
    execFileSync("sh", ["-c", 'git -C "$1" archive "$2" app/src app/ui site | tar -x -C "$3"', "sh", depot, base, copie], { maxBuffer: 1 << 28 });
    cotes.push(["avant", copie]);
  }
  const brouillon = mkdtempSync(join(tmpdir(), "parcours-"));   // miniflare y laisse 2 Mo par passage
  if (garder) rmSync(join(sortie, "ecrans"), { recursive: true, force: true });
  const file = noms.flatMap((nom) => cotes.map(([cote, d]) => ({ nom, cote, depot: d, images: garder && join(tmpdir(), "parcours-images"), sortie: garder && join(sortie, "ecrans", nom, cote) }))), rendus = {};
  // Deux par cœur : un parcours attend plus qu'il ne calcule.
  await Promise.all(Array.from({ length: availableParallelism() * 2 }, async () => {
    for (let t; (t = file.shift());) {
      if (t.sortie) mkdirSync(t.sortie, { recursive: true });
      const e = fork(process.argv[1], [], { env: { ...process.env, TMPDIR: brouillon, NODE_USE_ENV_PROXY: "1", NODE_NO_WARNINGS: "1" } });
      (rendus[t.nom] ||= {})[t.cote] = await new Promise((ok) => { e.once("message", ok); e.once("exit", (c) => ok({ ecrans: [], mots: [], erreurs: ["arrêté en route (" + c + ")"] })); e.send(t); });
    }
  }));
  rmSync(brouillon, { recursive: true, force: true });
  if (copie) rmSync(copie, { recursive: true, force: true });
  let rates = 0;
  for (const nom of noms) {
    const { ecrans, erreurs } = rendus[nom].apres;
    console.log((erreurs.length ? "ECHEC " : "OK    ") + nom + " : " + ecrans.length + " écrans");
    for (const e of new Set(erreurs)) { rates++; console.log("      " + e); }
  }
  if (avant) { const { comparer } = await import("./parcours-images.mjs"); await comparer(chromium, sortie, noms, rendus); }
  console.log("\n" + Math.round((Date.now() - debut) / 1000) + " s, " + rates + " défaut" + (rates > 1 ? "s" : ""));
  process.exit(rates ? 1 : 0);
}
