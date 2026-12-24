// Icônes et composants de l'interface (choix de nouss) : pas de caractère façon emoji (←, →, ▼, ★,
// ♂, ♥…), dont le rendu change d'un système à l'autre, mais une icône SVG ; pas de <datalist> ni de
// champ numérique du navigateur, mais un composant maison. Les commentaires ne comptent pas.
// Couleurs : chaque page a sa copie de celles de l'identité (DESIGN.md) ; app/ui/index.html fait foi.
// Usage : node verif-interface.mjs <dépôt>
import { readFileSync, readdirSync } from "node:fs";
const depot = process.argv[2];
const pages = ["app/ui/index.html", "site/worker.js", ...readdirSync(depot + "/site").filter((n) => n.endsWith(".html")).map((n) => "site/" + n)];
// Champs numériques d'avant la règle (création d'un serveur) : n'en ajouter aucun, retirer d'ici ceux
// qui passent au composant maison.
const anciens = new Set(["creaJoueursMax", "creaVue", "creaSimulation", "creaSpawn"]);
const EMOJI = /[\u2190-\u21FF\u2300-\u23FF\u25A0-\u27BF\u2B00-\u2BFF\u{1F000}-\u{1FAFF}]/u;
const vide = (s) => s.replace(/[^\n]/g, " ");
let fautes = 0;
const dire = (f, i, quoi) => { console.log("ECHEC " + f + ":" + (i + 1) + " : " + quoi); fautes++; };
for (const f of pages) {
  const texte = readFileSync(depot + "/" + f, "utf8").replace(/<!--[\s\S]*?-->/g, vide).replace(/(^|\s)\/\*[\s\S]*?\*\//g, vide);
  texte.split("\n").forEach((brute, i) => {
    const ligne = brute.replace(/(^|\s)\/\/.*$/, "");
    const c = EMOJI.exec(ligne);
    if (c) dire(f, i, "caractère façon emoji « " + c[0] + " » (mets une icône SVG)");
    if (/<datalist\b|createElement\(["']datalist/.test(ligne)) dire(f, i, "<datalist> (composant maison)");
    if (/\.type\s*=\s*["']number["']/.test(ligne)) dire(f, i, "champ numérique du navigateur (composant maison)");
  });
  // Sur toute la page : une balise peut tenir sur plusieurs lignes.
  for (const m of texte.matchAll(/<input\b[^>]*\btype=\\?["']?number\b[^>]*/g)) {
    const id = /\bid="([^"]+)"/.exec(m[0]);
    if (!id || !anciens.delete(id[1])) dire(f, texte.slice(0, m.index).split("\n").length - 1, "champ numérique du navigateur (composant maison)");
  }
}
// Clés : les listes de sept couleurs.
// Les textes secondaires sont plus clairs sur le site, exprès : pas comparés.
const COMMUNES = ["mur", "tableau", "puits", "survol", "filet", "bord", "texte", "ruban", "cle", "encre", "ok", "attente", "erreur"];
const couleurs = (f) => {
  const texte = readFileSync(depot + "/" + f, "utf8"), racine = (/:root\s*\{[^}]*\}/.exec(texte) || [""])[0];
  return { ...Object.fromEntries(COMMUNES.map((n) => [n, (new RegExp("--" + n + ":\\s*([^;]+);").exec(racine) || [])[1]])),
    cles: [...texte.matchAll(/const COULEURS(?:_CLE)? = (\[(?:"#\w{6}"(?:, )?){7}\])/g)].map((m) => m[1]) };
};
const modele = couleurs("app/ui/index.html");
if (!modele.cles.length || COMMUNES.some((n) => !modele[n])) dire("app/ui/index.html", 0, "couleurs de référence introuvables");
for (const f of pages) {
  const c = couleurs(f);
  for (const n of COMMUNES) if (c[n] && c[n] !== modele[n]) dire(f, 0, "--" + n + " vaut " + c[n] + ", " + modele[n] + " dans app/ui/index.html");
  if (c.cles.some((x) => x !== modele.cles[0])) dire(f, 0, "couleurs de clé différentes de app/ui/index.html");
}
// Les jeux montrés à la création d'un serveur PvP : ceux de sa page, sauf les retirés (Bedwars n'y est qu'une fois).
const liste = (f, nom) => { const t = readFileSync(depot + "/site/" + f, "utf8"), d = t.indexOf("const " + nom + " = [") + nom.length + 9; return Function("return " + t.slice(d, t.indexOf("]" + (nom === "MODES_PVP" ? ".map" : ";"), d) + 1))(); };
const montres = new Set(liste("gestion.html", "JEUX_PVP").map((j) => j[0])), page = new Set(liste("serveur.html", "MODES_PVP").filter((m) => !m[4] && m[0] !== "bedwarsduo").map((m) => m[1]));
for (const n of [...montres].filter((x) => !page.has(x)).concat([...page].filter((x) => !montres.has(x)))) { console.log("ECHEC jeu PvP « " + n + " » : dans une seule des listes JEUX_PVP (gestion.html) et MODES_PVP (serveur.html)"); fautes++; }
for (const id of anciens) { console.log("ECHEC exception devenue inutile, à retirer d'ici : " + id); fautes++; }
if (fautes) process.exit(1);
console.log(pages.length + " fichiers d'interface vérifiés");
