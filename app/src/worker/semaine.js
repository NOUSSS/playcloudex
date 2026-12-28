// Ce que la page d'un serveur montre de la semaine et du mois : les relevés du jour (releverJours) mis bout à bout. Seules des sommes
// et quelques faits en sortent, jamais une position ni un compteur brut.

const CM = ["walk", "sprint", "crouch", "swim", "walk_on_water", "walk_under_water", "climb", "fly", "aviate", "horse", "boat", "minecart", "pig", "strider", "happy_ghast", "nautilus"];
export const somme = (k, prefixe) => { let t = 0; for (const x in k) if (x.startsWith(prefixe)) t += k[x]; return t; };
const secondes = (k) => (k["custom/play_time"] || k["custom/play_one_minute"] || 0) / 20;
export const COLONNES = {
  minecraft: { secondes, creatures: (k) => k["custom/mob_kills"] || 0, blocsMines: (k) => somme(k, "mined/"), km: (k) => CM.reduce((t, x) => t + (k["custom/" + x + "_one_cm"] || 0), 0) / 1e5, morts: (k) => k["custom/deaths"] || 0 },
  palworld: { especes: (k) => k.especes || 0, captures: (k) => k.captures || 0, boss: (k) => k.boss || 0, niveau: (k) => k.niveau || 0, fabrique: (k) => k.fabrique || 0 },
};
const UN_JOUR = 86400000, JOURS = 7;
export const jourPlus = (jour, n) => new Date(Date.parse(jour) + n * UN_JOUR).toISOString().slice(0, 10);

// Les joueurs dont le premier état lu tombe à partir de ce jour-là : sans leur état d'avant, tout ce qu'ils ont fait depuis toujours
// passerait pour un gain.
export function sansDepart(mois, direct, depuis, jourDe) {
  const vus = new Set(), r = [];
  for (const x of [...mois.flatMap((m) => m.releves), ...(direct ? [direct] : [])]) for (const u in x.j || {}) if (!vus.has(u)) { vus.add(u); if (jourDe(x.d) >= depuis) r.push(u); }
  return r;
}
// Le dernier état d'un joueur dans un mois de relevés, ou null.
export function etatFinal(m, u) {
  let r = null;
  for (const x of m.releves) if (x.j && u in x.j) r = x.j[u] && { ...r, ...x.j[u] };
  return r;
}

// Ce que chacun a gagné chaque jour : { jour: { uuid: { compteur: gain } } }. mois : les fichiers de relevés à la suite ; direct : l'état
// d'après le dernier relevé ({ d, j }) ; departs : l'état d'avant ces fichiers ; ne : le jour de création du serveur, si rien n'a été relevé avant ;
// suite : d'autres fichiers précèdent, un inconnu y est donc un nouveau.
export function gainsParJour(mois, direct, ne, jourDe, departs = {}, suite = false) {
  const etats = { ...departs }, jours = {};
  let base = !suite;
  for (const x of [...mois.flatMap((m) => m.releves), ...(direct ? [direct] : [])]) {
    if (!x.j || x.illisible) continue;
    const jour = jourDe(x.d), neuf = base && jour === ne;
    for (const [u, k] of Object.entries(x.j)) {
      if (!k) { delete etats[u]; continue; }
      const avant = etats[u], g = {};
      // Premier relevé d'un vieux serveur, ou joueur importé avec ses heures : un point de départ. Retour à une sauvegarde : rien de gagné.
      const compte = !x.r && (avant || !base || neuf) && (avant || secondes(k) <= 12 * 3600);
      if (compte) for (const c in k) { const n = k[c] - ((avant && avant[c]) || 0); if (n > 0 && !c.startsWith("etat/")) g[c] = n; }
      etats[u] = { ...avant, ...k };
      if (!Object.keys(g).length) continue;
      const du = (jours[jour] = jours[jour] || {}), deja = (du[u] = du[u] || {});
      for (const c in g) deja[c] = (deja[c] || 0) + g[c];
    }
    base = false;
  }
  return { jours, etats };
}

// Secondes en jeu par jour et par pseudo (Palworld ne compte pas le temps) : <id>/presences.
function tempsPresents(presences, jourDe) {
  const r = {};
  for (const f of presences) for (const [qui, a, d] of f.joueurs || []) {
    const jour = jourDe(a * 1000), nom = String(qui).toLowerCase();
    (r[jour] = r[jour] || {})[nom] = (r[jour][nom] || 0) + Math.max(0, d - a);
  }
  return r;
}

export const plusGros = (g, prefixe) => { let r = null; for (const x in g) if (x.startsWith(prefixe) && (!r || g[x] > g[r])) r = x; return r && r.slice(prefixe.length); };
const PREMIERS = ["ender_dragon", "wither", "warden", "elder_guardian"];
// Records d'un jour : [nom, compteur, à partir de combien, préfixe de ce qui l'illustre].
const RECORDS = {
  minecraft: [["blocs", COLONNES.minecraft.blocsMines, 1000, "mined/"], ["creatures", COLONNES.minecraft.creatures, 300, "killed/"]],
  palworld: [["captures", COLONNES.palworld.captures, 15, "capturesParEspece/"]],
};

// Ce qui sort de l'ordinaire dans la semaine, le plus rare d'abord : { u, t, n, jour, quoi } ; la page le met en phrase.
function faitsDeLaSemaine(jeu, jours, etats, semaine) {
  const faits = [], poser = (rang, f) => faits.push({ rang, ...f }), joueurs = new Set(semaine.flatMap((j) => Object.keys(jours[j] || {})));
  for (const u of joueurs) {
    const total = {}, dernier = {}, etat = etats[u];
    if (!etat) continue;
    for (const jour of semaine) for (const [c, n] of Object.entries((jours[jour] || {})[u] || {})) { total[c] = (total[c] || 0) + n; dernier[c] = jour; }
    const avant = Object.keys(jours).filter((j) => j < semaine[0] && jours[j][u]);
    for (const [quoi, compte, seuil, prefixe] of RECORDS[jeu]) {
      const meilleur = semaine.map((j) => [j, compte((jours[j] || {})[u] || {})]).sort((a, b) => b[1] - a[1])[0];
      if (meilleur[1] < seuil || avant.length < 3 || avant.some((j) => compte(jours[j][u]) >= meilleur[1])) continue;
      poser(3, { u, t: "record", c: quoi, n: meilleur[1], jour: meilleur[0], quoi: plusGros(jours[meilleur[0]][u], prefixe) });
    }
    if (jeu === "palworld") {
      if (total.bossTours) poser(1, { u, t: "tour", n: total.bossTours, jour: dernier.bossTours });
      if (total.niveau) poser(4, { u, t: "niveau", n: etat.niveau, jour: dernier.niveau });
      if (total.especes > 2) poser(2, { u, t: "especes", n: total.especes, jour: dernier.especes, quoi: Object.keys(total).filter((c) => c.startsWith("capturesParEspece/") && total[c] === etat[c]).map((c) => c.slice(18)).pop() });
      if (total.boss > 2) poser(5, { u, t: "boss", n: total.boss, jour: dernier.boss });
      continue;
    }
    for (const quoi of PREMIERS) { const c = "killed/" + quoi; if (total[c] && total[c] === etat[c]) poser(0, { u, t: "premier", n: total[c], jour: dernier[c], quoi }); }
    const debris = total["mined/ancient_debris"] || 0, diamants = (total["mined/diamond_ore"] || 0) + (total["mined/deepslate_diamond_ore"] || 0);
    if (debris > 3) poser(1, { u, t: "debris", n: debris, jour: dernier["mined/ancient_debris"] });
    if (diamants > 9) poser(2, { u, t: "diamants", n: diamants, jour: dernier["mined/deepslate_diamond_ore"] || dernier["mined/diamond_ore"] });
    const morts = total["custom/deaths"] || 0, tueur = plusGros(total, "killed_by/"), km = Math.round((total["custom/aviate_one_cm"] || 0) / 1e5);
    if (morts > 2) poser(4, { u, t: "morts", n: morts, jour: dernier["custom/deaths"], ...(tueur && total["killed_by/" + tueur] > 1 ? { quoi: tueur, dont: total["killed_by/" + tueur] } : {}) });
    if (km > 19) poser(5, { u, t: "vol", n: km, jour: dernier["custom/aviate_one_cm"] });
    if (total["custom/traded_with_villager"] > 49) poser(6, { u, t: "echanges", n: total["custom/traded_with_villager"], jour: dernier["custom/traded_with_villager"] });
    if (total["custom/fish_caught"] > 29) poser(6, { u, t: "peche", n: total["custom/fish_caught"], jour: dernier["custom/fish_caught"] });
  }
  // Une sorte et un joueur à la fois tant qu'il y en a d'autres : trois records du même ne se montrent pas ensemble.
  const choisis = [], vusU = {}, vusT = {};
  while (faits.length && choisis.length < 24) {
    faits.sort((a, b) => a.rang + 3 * ((vusU[a.u] || 0) + (vusT[a.t] || 0)) - (b.rang + 3 * ((vusU[b.u] || 0) + (vusT[b.t] || 0))) || b.n - a.n);
    const { rang, ...f } = faits.shift();
    vusU[f.u] = (vusU[f.u] || 0) + 1; vusT[f.t] = (vusT[f.t] || 0) + 1;
    choisis.push(f);
  }
  return choisis;
}

// Rend { jour, depuis, semaine, mois, jours, faits }. semaine et mois : { uuid: { colonne: gain } } ; jours : les sept derniers, qui y a
// joué et combien de secondes (null : pas mesuré). noms : { uuid: pseudo }, pour les présences.
export function resumeSemaine({ jeu, mois, direct, departs, ne, presences = [], noms = {}, maintenant, jourDe }) {
  const auj = jourDe(maintenant), { jours, etats } = gainsParJour(mois, direct, ne, jourDe, departs), semaine = Array.from({ length: JOURS }, (_, i) => jourPlus(auj, i - JOURS + 1));
  const temps = jeu === "palworld" ? tempsPresents(presences, jourDe) : null;
  const cumul = (choisis) => {
    const total = {}, r = {};
    for (const jour of choisis) for (const [u, g] of Object.entries(jours[jour] || {})) { const t = (total[u] = total[u] || {}); for (const c in g) t[c] = (t[c] || 0) + g[c]; }
    for (const u in total) r[u] = Object.fromEntries(Object.entries(COLONNES[jeu]).map(([nom, f]) => [nom, Math.round(f(total[u]) * 10) / 10]));
    return r;
  };
  const releves = mois.flatMap((m) => m.releves), premier = releves[0] || direct, raconte = moisDuRecap(auj), releve = releves.length ? jourDe(releves[releves.length - 1].d) : "";
  return {
    jour: auj, depuis: premier ? jourDe(premier.d) : null,
    semaine: cumul(semaine), mois: cumul(Object.keys(jours).filter((j) => j.slice(0, 7) === auj.slice(0, 7))),
    jours: semaine.map((jour) => {
      const la = jours[jour] || {}, vus = (temps && temps[jour]) || {}, qui = {};
      // Palworld compte les objets fabriqués pour toute la guilde : à eux seuls, ils ne disent pas qui était là.
      for (const u in la) if (!temps || Object.keys(la[u]).some((c) => c !== "fabrique")) qui[u] = temps ? vus[String(noms[u] || "").toLowerCase()] || null : Math.round(secondes(la[u]));
      if (temps) for (const u in noms) if (vus[String(noms[u]).toLowerCase()]) qui[u] = vus[String(noms[u]).toLowerCase()];
      return { jour, qui };
    }),
    faits: faitsDeLaSemaine(jeu, jours, etats, semaine),
    // Le mois à raconter (recap.js), et la part de chacun dans ce qu'il faut pour remplir ses écrans : lui non plus ne lit que les jours relevés.
    recap: { mois: raconte, parts: Object.fromEntries(Object.entries(cumul(Object.keys(jours).filter((j) => j.startsWith(raconte) && j <= releve))).map(([u, x]) => [u, jeu === "palworld" ? x.captures / 20 : x.secondes / 18000])) },
  };
}

// Le mois en cours à partir du 20, sinon celui d'avant.
export const moisDuRecap = (auj) => (auj.slice(8) >= "20" ? auj : jourPlus(auj.slice(0, 7) + "-01", -1)).slice(0, 7);

// Sans les joueurs cachés de la page. recap : le mois, si les autres ont de quoi le raconter.
export function sansJoueurs(r, caches) {
  const garder = (o) => Object.fromEntries(Object.entries(o).filter(([u]) => !caches.has(u.toLowerCase())));
  const recap = r.recap && Object.values(garder(r.recap.parts)).reduce((a, b) => a + b, 0) >= 1 ? r.recap.mois : null;
  return { ...r, recap, semaine: garder(r.semaine), mois: garder(r.mois), jours: r.jours.map((j) => ({ ...j, qui: garder(j.qui) })), faits: r.faits.filter((f) => !caches.has(f.u.toLowerCase())) };
}
