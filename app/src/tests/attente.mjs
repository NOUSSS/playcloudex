// Les seules attentes des bancs du navigateur : un état de la page, jamais un délai choisi au jugé, qui casse sur une
// machine lente et fait perdre du temps aux autres. verif-bancs.mjs refuse waitForTimeout ailleurs.
const enVol = new WeakMap();

// Compte les requêtes d'une page : à appeler avant son premier goto.
export const suivre = (p) => {
  const v = { requetes: new Set(), bouge: Date.now() }; enVol.set(p, v);
  // Celles de la page quittée ne disent pas toujours leur fin, même lancées pendant qu'on la quitte : la nouvelle page, une fois là, les oublie.
  let page = null;
  p.on("request", (r) => { if (r.isNavigationRequest() && r.frame() === p.mainFrame()) { v.requetes.clear(); page = r; } v.requetes.add(r); v.bouge = Date.now(); });
  p.on("framenavigated", (f) => { if (f !== p.mainFrame() || !page) return; for (const r of v.requetes) if (r !== page) v.requetes.delete(r); page = null; });
  for (const fin of ["requestfinished", "requestfailed"]) p.on(fin, (r) => { v.requetes.delete(r); v.bouge = Date.now(); });
  return p;
};

// La page a traité ce qu'elle vient de recevoir (messages compris) et l'a dessiné. Vrai si une animation courte court encore.
export const dessiner = (p) => p.evaluate(() => new Promise((vu) => setTimeout(() => requestAnimationFrame(() => requestAnimationFrame(() =>
  vu(document.getAnimations().some((a) => a.playState === "running" && a.effect.getComputedTiming().endTime < 3000)))), 0)))
  .catch(() => true);   // page qui se recharge : on regarde de nouveau

// Le calme : un moment sans requête (l'une en lance souvent une autre), ni animation courte. Vingt secondes au plus.
export const attendre = async (p) => {
  const v = enVol.get(p), limite = Date.now() + 20000;
  let anime;
  // Une page occupée n'a peut-être pas encore lancé sa requête suivante : elle répond d'abord, puis on regarde.
  do { anime = await dessiner(p); await p.waitForTimeout(50); } while ((anime || v.requetes.size || Date.now() - v.bouge < 250) && Date.now() < limite);
  await dessiner(p);
};

// Attend que « lire » rende vrai, dix secondes au plus ; rend sa dernière réponse.
export const jusqua = async (lire, max = 10000) => {
  let r;
  for (const limite = Date.now() + max; !(r = await lire()) && Date.now() < limite;) await new Promise((ok) => setTimeout(ok, 50));
  return r;
};

// Une valeur qui glisse (la carte s'anime image par image) : la rend quand elle ne bouge plus.
export const fixe = async (p, lire) => {
  await attendre(p);
  let avant = await lire(), pareil = 0;
  for (const limite = Date.now() + 10000; pareil < 3 && Date.now() < limite;) {
    await p.waitForTimeout(80);
    const r = await lire(); pareil = r === avant ? pareil + 1 : 0; avant = r;
  }
  return avant;
};

// Seul délai fixe permis : prouver que rien n'arrive après une minuterie connue, qui se nomme.
export const laisserPasser = (p, ms, minuterie) => { if (!minuterie) throw new Error("laisserPasser : quelle minuterie ?"); return p.waitForTimeout(ms); };
