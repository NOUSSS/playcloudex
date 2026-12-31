// Le récap d'un mois (Wrapped) : ce que le groupe et chacun ont fait, tiré des relevés du jour. Comme semaine.js, il n'en sort que des
// sommes, jamais une position ni un compteur brut. Un joueur caché ne compte nulle part.
import { COLONNES, gainsParJour, plusGros, somme } from "./semaine.js";

const c = (nom) => (k) => k["custom/" + nom] || 0, col = (jeu, nom) => COLONNES[jeu][nom], pal = (nom) => (k) => k[nom] || 0;
const diamants = (k) => (k["mined/diamond_ore"] || 0) + (k["mined/deepslate_diamond_ore"] || 0);
// Un titre par joueur : [titre, compteur, à partir de combien]. La page a les mots.
const TITRES = {
  minecraft: [["pilier", col("minecraft", "secondes"), 18000], ["taupe", col("minecraft", "blocsMines"), 1000], ["faucheuse", col("minecraft", "creatures"), 300], ["architecte", (k) => k.poses || 0, 500],
    ["fusee", col("minecraft", "km"), 50], ["cible", c("deaths"), 5], ["coffre", diamants, 20], ["comptoir", c("traded_with_villager"), 50], ["hamecon", c("fish_caught"), 20], ["ferme", c("animals_bred"), 20],
    ["grimoire", c("enchant_item"), 15], ["marmotte", c("sleep_in_bed"), 10], ["guillotine", c("player_kills"), 5], ["ressort", c("jump"), 5000], ["eponge", (k) => c("damage_taken")(k) / 20, 200]],
  palworld: [["filet", pal("captures"), 10], ["encyclopedie", pal("especes"), 3], ["marteau", pal("boss"), 3], ["echelle", pal("niveau"), 3], ["hamecon", pal("peche"), 10], ["torche", pal("donjons"), 3], ["boussole", pal("zones"), 5]],
};

// Chacun reçoit ce qui le distingue : sa part du groupe dans une chose, comparée à sa part de tout le reste. Celui qui joue le plus
// serait sinon premier partout, et les autres n'auraient rien. Moins d'une heure de jeu : le fantôme, un seul.
function titres(jeu, totaux) {
  const joueurs = Object.keys(totaux), L = TITRES[jeu], sommes = L.map(([, f]) => joueurs.reduce((t, u) => t + f(totaux[u]), 0)), choix = [], r = {}, pris = new Set(), temps = COLONNES[jeu].secondes, bref = (u) => temps && temps(totaux[u]) < 3600;
  for (const u of joueurs.filter((x) => !bref(x))) {
    const parts = L.map(([, f], i) => (sommes[i] ? f(totaux[u]) / sommes[i] : 0)), habituelle = Math.max(.03, parts.reduce((a, b) => a + b, 0) / L.length);
    L.forEach(([titre, f, seuil], i) => { const n = f(totaux[u]); if (n >= seuil) choix.push({ u, titre, n: Math.round(n), note: parts[i] / habituelle, force: n / seuil }); });
  }
  for (const x of choix.sort((a, b) => b.note - a.note || b.force - a.force)) if (!r[x.u] && !pris.has(x.titre)) { r[x.u] = [x.titre, x.n]; pris.add(x.titre); }
  const fantome = joueurs.length > 2 && joueurs.filter(bref).sort((a, b) => temps(totaux[a]) - temps(totaux[b]))[0];
  if (fantome) r[fantome] = ["fantome", Math.round(temps(totaux[fantome]))];
  return r;
}

// Les deux qui ont le plus joué en même temps : en secondes quand les présences couvrent le mois, sinon en jours communs.
function ensemble(jours, presences, uuidDe, mois) {
  const paires = {}, compter = (a, b, n) => { if (a !== b && n > 0) { const cle = [a, b].sort().join(" "); paires[cle] = (paires[cle] || 0) + n; } };
  const la = presences.map(([qui, a, d]) => [uuidDe(qui), a, d]).filter(([u]) => u).sort((x, y) => x[1] - y[1]), mesure = la.length > 0 && la[0][1] * 1000 < Date.parse(mois + "-08");
  if (mesure) la.forEach(([u, a, d], i) => { for (let k = i + 1; k < la.length && la[k][1] < d; k++) compter(u, la[k][0], Math.min(d, la[k][2]) - la[k][1]); });
  else for (const j of Object.values(jours)) { const l = Object.keys(j); l.forEach((u, i) => l.slice(i + 1).forEach((v) => compter(u, v, 1))); }
  return { unite: mesure ? "secondes" : "jours", paires: Object.entries(paires).filter(([, n]) => n >= (mesure ? 3600 : 3)).map(([cle, n]) => [...cle.split(" "), n]).sort((a, b) => b[2] - a[2]) };
}

// mois : "2026-12" ; releve : le fichier de ce mois ; departs : l'état de chacun avant lui ; presences : [pseudo, arrivée, départ] ;
// noms : { uuid: pseudo } ; estBloc : un objet qui se pose ; caches : les joueurs à taire. null : rien à raconter.
export function recapDuMois({ jeu, mois, releve, departs, ne, presences, noms, estBloc, caches, jourDe }) {
  const { jours: tous } = gainsParJour([releve], null, ne, jourDe, departs, ne === null), jours = {}, totaux = {}, pal = jeu === "palworld", C = COLONNES[jeu], secondes = C.secondes || (() => 0);
  for (const [jour, qui] of Object.entries(tous)) if (jour.startsWith(mois)) for (const [u, g] of Object.entries(qui)) {
    if (caches.has(u.toLowerCase()) || (pal && Object.keys(g).every((x) => x === "fabrique"))) continue;   // compté pour toute la guilde
    (jours[jour] = jours[jour] || {})[u] = g;
    const t = (totaux[u] = totaux[u] || {});
    for (const x in g) t[x] = (t[x] || 0) + g[x];
  }
  for (const u in totaux) if (!pal && secondes(totaux[u]) < 600) { delete totaux[u]; for (const j of Object.values(jours)) delete j[u]; }
  for (const t of Object.values(totaux)) { let n = 0; for (const x in t) if (x.startsWith("used/") && estBloc(x.slice(5))) n += t[x]; if (!pal) t.poses = n; }
  const joueurs = Object.keys(totaux);
  if (!joueurs.length) return null;

  const parNom = {}, total = {}, r = {}, plus = (g, p) => { const id = plusGros(g, p); return id ? [id, g[p + id]] : null; };
  for (const u in noms) if (totaux[u]) parNom[String(noms[u]).toLowerCase()] = u;
  for (const t of Object.values(totaux)) for (const x in t) total[x] = (total[x] || 0) + t[x];
  const premier = (f) => joueurs.map((u) => [u, f(totaux[u])]).filter(([, n]) => n > 0).sort((a, b) => b[1] - a[1])[0] || null;
  const present = {};
  for (const [qui, a, d] of presences) { const u = parNom[String(qui).toLowerCase()], j = jourDe(a * 1000); if (u && j.startsWith(mois)) { const x = (present[j] = present[j] || {}); x[u] = (x[u] || 0) + Math.max(0, d - a); } }
  const temps = pal ? present : Object.fromEntries(Object.entries(jours).map(([j, qui]) => [j, Object.fromEntries(Object.entries(qui).map(([u, g]) => [u, secondes(g)]))]));
  const duJour = Object.fromEntries(Object.entries(temps).map(([j, qui]) => [j, Math.round(Object.values(qui).reduce((a, b) => a + b, 0))]).filter(([, n]) => n > 0));
  const duos = ensemble(jours, presences, (n) => parNom[String(n).toLowerCase()], mois), titre = titres(jeu, totaux);

  for (const u of joueurs) {
    const t = totaux[u], jour = Object.entries(temps).map(([j, qui]) => [j, Math.round(qui[u] || 0)]).sort((a, b) => b[1] - a[1])[0], pote = duos.paires.find((p) => p[0] === u || p[1] === u);
    const s = pal ? Object.values(present).reduce((n, qui) => n + (qui[u] || 0), 0) : secondes(t);
    r[u] = { nom: noms[u] || null, secondes: Math.round(s), jour: jour && jour[1] ? jour : null, pote: pote ? [pote[0] === u ? pote[1] : pote[0], pote[2]] : null, titre: titre[u] || null,
      ...(pal ? { captures: t.captures || 0, especes: t.especes || 0, boss: t.boss || 0, pal: plus(t, "capturesParEspece/") }
        : { blocs: C.blocsMines(t), poses: t.poses, creatures: C.creatures(t), km: Math.round(C.km(t)), morts: C.morts(t), bloc: plus(t, "mined/"), creature: plus(t, "killed/"), tueur: plus(t, "killed_by/") }) };
  }
  const groupe = { secondes: Object.values(duJour).reduce((a, b) => a + b, 0), duo: joueurs.length > 2 && duos.paires[0] ? duos.paires[0] : null, unite: duos.unite };
  // Le plus gros, et qui en a fait le plus.
  const avec = (p) => { const x = plus(total, p); return x && [...x, ...premier((t) => t[p + x[0]] || 0)]; };
  if (pal) Object.assign(groupe, { captures: total.captures || 0, especes: Object.keys(total).filter((x) => x.startsWith("capturesParEspece/")).map((x) => x.slice(18)), boss: total.boss || 0, tours: total.bossTours || 0, peche: total.peche || 0, pal: avec("capturesParEspece/"), chasseur: premier((t) => t.boss || 0) });
  else {
    const mort = premier(C.morts), tueur = mort && plus(totaux[mort[0]], "killed_by/");
    Object.assign(groupe, { blocs: C.blocsMines(total), poses: somme(total, "poses"), creatures: C.creatures(total), km: Math.round(C.km(total)), morts: C.morts(total), bloc: plus(total, "mined/"), creature: avec("killed/"), mort: mort && [...mort, ...(tueur || [])] });
  }
  const dernier = releve.releves[releve.releves.length - 1];
  return { mois, jusqua: jourDe(dernier.d), jours: duJour, groupe, joueurs: r };
}
