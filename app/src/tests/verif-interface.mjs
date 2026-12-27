// Icônes et composants de l'interface : pas de caractère façon emoji (←, →, ▼, ★,
// ♂, ♥…), dont le rendu change d'un système à l'autre, mais une icône SVG ; pas de <datalist> ni de
// champ numérique du navigateur, mais un composant maison. Les commentaires ne comptent pas.
// Couleurs et boutons du site : dans site/commun.html seulement. Une page place un bouton et change sa taille ; elle ne le repeint pas.
// L'interface locale (app/ui/index.html) a sa copie des couleurs, la même.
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
const modele = couleurs("app/ui/index.html"), COMMUN = "site/commun.html", commun = couleurs(COMMUN);
if (!modele.cles.length || COMMUNES.some((n) => !modele[n] || !commun[n])) dire(COMMUN, 0, "couleurs communes introuvables, ici ou dans app/ui/index.html");
for (const f of pages) {
  const c = couleurs(f);
  for (const n of COMMUNES) if (c[n] && c[n] !== modele[n]) dire(f, 0, "--" + n + " vaut " + c[n] + ", " + modele[n] + " dans app/ui/index.html");
  if (c.cles.some((x) => x !== modele.cles[0])) dire(f, 0, "couleurs de clé différentes de app/ui/index.html");
}
const styles = (f) => [...readFileSync(depot + "/" + f, "utf8").matchAll(/<style>[\s\S]*?<\/style>/g)].map((m) => ({ debut: m.index, css: m[0].replace(/\/\*[\s\S]*?\*\//g, vide) }));
const noms = new Map([...styles(COMMUN)[0].css.matchAll(/(--[\w-]+):\s*([^;]+);/g)].map((m) => [m[1], m[2]]));
const parValeur = new Map([...noms].filter(([, v]) => /^(#|rgba)/.test(v)).reverse().map(([n, v]) => [v.toLowerCase(), n]));
// La landing a sa police et ses marges.
const PROPRES = { "site/index.html": ["--police", "--marge"] };
const ALLURE = /^(background|color|border|box-shadow|text-shadow|opacity|filter|outline|transition|text-decoration|text-transform|letter-spacing)(-|$)|^font(-family|-weight|-style)?$/;
const COMPOSANT = /(?<![\w-])(?:pl-)?bouton(?![\w-])/;
const VARIANTES = new Set([...styles(COMMUN)[0].css.matchAll(/\.pl-bouton\)\.(\w+)/g)].map((m) => m[1]));
// Classes et identifiants posés sur un bouton : « .md-carre » seul le vise aussi.
const compagnons = new Set();
for (const f of pages.filter((f) => f.startsWith("site/"))) for (const m of readFileSync(depot + "/" + f, "utf8").matchAll(/([^<>{}]{0,120})\bclasse?(?:=|: )"([^"]*)"([^<>{}]{0,120})/g)) {
  if (!COMPOSANT.test(m[2])) continue;
  for (const n of m[2].split(/\s+/)) if (/^[\w-]+$/.test(n) && !VARIANTES.has(n)) compagnons.add("." + n);
  for (const id of (m[1] + m[3]).matchAll(/\bid(?:=|: )"([\w-]+)"/g)) compagnons.add("#" + id[1]);
}
for (const f of pages) for (const m of readFileSync(depot + "/" + f, "utf8").matchAll(/\b(\w+) = bouton\(.{0,200}?\b\1\.id = "([\w-]+)"/g)) compagnons.add("#" + m[2]);
const vise = (selecteur) => {
  const dernier = selecteur.trim().replace(/:(?:not|has)\((?:[^()]|\([^()]*\))*\)/g, "").split(/[\s>+~]+(?![^(]*\))/).pop();
  return /^(a|button)?[.#:]/.test(dernier) && (dernier.match(/[.#][\w-]+/g) || []).some((n) => compagnons.has(n));
};
for (const f of pages.filter((f) => f.startsWith("site/") && f !== COMMUN)) {
  const texte = readFileSync(depot + "/" + f, "utf8"), ligne = (i) => texte.slice(0, i).split("\n").length - 1;
  for (const { debut, css } of styles(f)) {
    for (const m of css.matchAll(/#[0-9a-f]{6}\b|rgba\([^)]*\)/gi)) if (parValeur.has(m[0].toLowerCase())) dire(f, ligne(debut + m.index), m[0] + " écrit en clair (var(" + parValeur.get(m[0].toLowerCase()) + "))");
    for (const m of css.matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
      const ici = ligne(debut + m.index + m[1].length), regles = m[2].split(";").map((d) => d.split(":")[0].trim());
      for (const n of regles) if (noms.has(n) && n !== "--cle" && !(PROPRES[f] || []).includes(n)) dire(f, ici, n + " redéfini (il vient de " + COMMUN + ")");
      const peint = regles.filter((n) => ALLURE.test(n));
      if (peint.length && m[1].split(/,(?![^(]*\))/).some(vise)) dire(f, ici, "bouton repeint (" + peint.join(", ") + ") : une variante de " + COMMUN);
    }
  }
}
// Les jeux montrés à la création d'un serveur PvP : ceux de sa page, sauf les retirés (Bedwars n'y est qu'une fois).
const liste = (f, nom) => { const t = readFileSync(depot + "/site/" + f, "utf8"), d = t.indexOf("const " + nom + " = [") + nom.length + 9; return Function("return " + t.slice(d, t.indexOf("]" + (nom === "MODES_PVP" ? ".map" : ";"), d) + 1))(); };
const montres = new Set(liste("gestion.html", "JEUX_PVP").map((j) => j[0])), page = new Set(liste("serveur.html", "MODES_PVP").filter((m) => !m[4] && m[0] !== "bedwarsduo").map((m) => m[1]));
for (const n of [...montres].filter((x) => !page.has(x)).concat([...page].filter((x) => !montres.has(x)))) { console.log("ECHEC jeu PvP « " + n + " » : dans une seule des listes JEUX_PVP (gestion.html) et MODES_PVP (serveur.html)"); fautes++; }
// Un ordre qui change quelque chose dit d'abord ce que ça entraîne, d'une fenêtre ou à l'écran : chaque ordre du site est rangé ici.
const DITS = new Set(("logicielChanger modsChanger modpackChanger reglagesChanger bedrock serveurSupprimer sauvegardeRevenir reparer memeJoueur bannir heberger arreter passer lienChanger adminRetirer "
  + "placeLiberer retours compteRejoindre consolesOuvrir distance droitsChanger").split(" "));
const SANS_SUITE = new Set(("annulerPassage consolesAnnuler prendre renoncer laisserTourner diagnostic commande arretVide debannir expulser operateur retirer joueurGerer pseudo inviter codeAjouter compteCouper ouvrirIci ticketAppareil packInstaller creer creerAnnuler creerChezMoi "
  + "parefeu boxOuvrir boxRevoir boxAnnuler boxPasser stockageReconnecter stockageLire placeLire droitsLire joueursLire modsLire reglagesLire sauvegardesLire consolesLire compteLire adminsLire creationInfos").split(" "));
for (const f of pages.filter((f) => f.startsWith("site/"))) {
  const texte = readFileSync(depot + "/" + f, "utf8");
  for (const m of texte.matchAll(/\b(?:ordre|ordreA|donner|agir|auPc)\((?:[\w.]+, )?((?:[\w.]+ \? )?"\w+"(?: : "\w+")?)/g)) for (const [, nom] of m[1].matchAll(/"(\w+)"/g))
    if (!DITS.has(nom) && !SANS_SUITE.has(nom)) dire(f, texte.slice(0, m.index).split("\n").length - 1, "ordre « " + nom + " » : dis ce qu'il entraîne avant de l'envoyer (Cloudex.confirmer), puis range-le dans DITS, ou dans SANS_SUITE s'il se défait d'un clic");
}
// Une phrase qui demande à la personne de faire ce que Cloudex peut faire seul. Celles-ci restent : ne rien ajouter sans raison,
// retirer d'ici celles qui partent.
const A_FAIRE = /(?:[Rr]echarge|[Aa]ctualise) (?:la|ta) page|[Rr]econnecte-toi|[Cc]onnecte-toi de nouveau|\b(?:[Oo]uvre|[Rr]ouvre|[Ll]ance|[Rr]elance) Cloudex\b(?!\.(?:exe|zip)| toi-même)|\b[Oo]uvre-le(?: là-bas)?, puis/;
const DEMANDEES = new Set([
  "Reconnecte-toi dans Minecraft, puis reviens ici.",
  "Ce pseudo a les commandes du jeu. Ouvre Cloudex sur le PC où tu joues, puis reconnecte-toi.",
  "Ton PC ne répond pas. Ouvre Cloudex dessus, puis réessaie.",
  "Ouvre Cloudex sur ton PC pour créer un serveur.",
  "Aucun serveur pour l’instant. Ouvre Cloudex sur ton PC pour créer le premier.",
  "Ouvre-le là-bas, puis choisis.",
  ". Ouvre-le là-bas, puis réessaie.",
  ". Allume-le et ouvre Cloudex, puis réessaie.",
  ". Ouvre-la, lance Cloudex, puis réessaie.",
  "Allume ton PC et ouvre Cloudex une fois. Tu peux ensuite fermer sa fenêtre et lancer ton serveur depuis ton téléphone.",
  "Cloudex est fermé sur ce PC. Ouvre-le, puis réessaie.",
  "Ouvre Cloudex sur ton PC, puis réessaie.",
  "Une nouvelle version de ton cloud attend. Reconnecte-toi à Cloudflare pour l’installer.",
  "Cloudex est fermé sur ton PC. Ouvre-le, puis réessaie.",
  "Tu n’es plus connecté. Recharge la page.",
  "Ouvre Cloudex sur ton PC, puis, ici, reconnecte-toi depuis Mon compte.",
  "Ouvre Cloudex, clique sur « Rejoindre des potes », puis colle ce lien.",
  "Ton PC est dans ce compte, mais pas encore cette page : reconnecte-toi avec la phrase dans une minute.",
  "Ouvre Cloudex sur un de tes PC pour la voir ou la changer.",
  "Reconnecte-toi",
  "Ouvre Cloudex sur un de tes PC pour changer ton compte.",
  "Les recettes n'ont pas pu être chargées. Recharge la page.",
]);
const demandees = new Set();
for (const f of pages.filter((f) => f.startsWith("site/"))) readFileSync(depot + "/" + f, "utf8").replace(/<!--[\s\S]*?-->/g, vide).split("\n").forEach((l, i) => {
  for (const [t] of l.replace(/(^|\s)\/\/.*$/, "").matchAll(/[^"`<>]+/g)) {
    if (!A_FAIRE.test(t)) continue;
    demandees.add(t.trim());
    if (!DEMANDEES.has(t.trim())) dire(f, i, "« " + t.trim() + " » : la page le fait elle-même (C.reveil ouvre Cloudex, relire, se relier) ; si seule la personne le peut, range la phrase dans DEMANDEES");
  }
});
for (const t of DEMANDEES) if (!demandees.has(t)) { console.log("ECHEC phrase partie, à retirer de DEMANDEES : " + t); fautes++; }
for (const id of anciens) { console.log("ECHEC exception devenue inutile, à retirer d'ici : " + id); fautes++; }
if (fautes) process.exit(1);
console.log(pages.length + " fichiers d'interface vérifiés");
