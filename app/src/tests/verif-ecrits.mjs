// La forme de ce qu'on écrit : commentaires courts, sans étiquette, récit, date ni demandeur ; textes affichés courts dans ce que la
// branche ajoute. Ce qu'un commentaire doit dire : .claude/rules/consignes.md.
// Usage : node verif-ecrits.mjs <dépôt> [commit de départ, sinon là où la branche quitte origin/main]
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
const depot = process.argv[2], LIGNES = 4, ENTETE = 30, TEXTE = 150;
const git = (...a) => execFileSync("git", ["-C", depot, ...a], { maxBuffer: 1 << 28, stdio: ["ignore", "pipe", "ignore"] }).toString();
let fautes = 0;
const dire = (f, n, quoi) => { console.log("ECHEC " + f + ":" + n + " : " + quoi); fautes++; };

const DIESE = /\.(ps1|sh|py|yml)$/, BARRES = /\.(cs|js|mjs|java|rs|html|css)$/;
const debut = (f) => DIESE.test(f) ? /^\s*(#(?!!)|<#)/ : BARRES.test(f) ? /^\s*(\/\/|\/\*|<!--)/ : null;
const commentaire = (f, l) => f.endsWith(".md") ? l : ((DIESE.test(f) ? /(?:^|\s)#(?!!).*/ : /(?:^|\s)(?:\/\/|\/\*|<!--).*|^\s*\*.*/).exec(l) || [""])[0];
const DATE = /\b\d{1,2}\/\d{1,2}\/20\d\d\b|\b(?:le|du|au|depuis) \d{1,2}\/\d{2}\b/;
const DEMANDEUR = /\b[Nn]ouss\b/, ANCIENS = /survie-?gifi|sons of the forest/i;
// Joueur inventé des essais, auteur du plugin.
const PSEUDO = new Set(["app/src/tests/banc-palworld.mjs", "app/src/navigateur/hote-factice.js", "app/src/pvp/plugin.yml"]);
// Installations d'avant, à reconnaître encore : ne rien ajouter ici.
const RECONNUS = new Set(["app/src/Cloudex.cs", "app/src/Compte.cs", "app/src/reglages.ps1", "app/src/worker/deployer.ps1"]);
const moi = "app/src/tests/verif-ecrits.mjs";
for (const f of git("ls-files", "-z").split("\0")) {
  if (f === moi || !(f.endsWith(".md") || debut(f))) continue;
  let lignes; try { lignes = readFileSync(depot + "/" + f, "utf8").split("\n"); } catch { continue; }
  lignes.forEach((l, i) => {
    if (DEMANDEUR.test(l) && !PSEUDO.has(f)) dire(f, i + 1, "qui l'a demandé ne s'écrit pas : garde la règle, retire le nom");
    if (DATE.test(commentaire(f, l))) dire(f, i + 1, "date dans un commentaire ou une consigne : elle est dans git");
    if (ANCIENS.test(l) && !RECONNUS.has(f)) dire(f, i + 1, "ancien nom du projet : cloudex-serveurs, ou Cloudex");
  });
}

// Ce qui ne dit rien de plus que le code, dans un commentaire seul sur sa ligne.
const VIDES = new Set("le la les l un une des du de d au aux et ou en à a ce cet cette ces son sa ses pour par sur dans est sont qui que the of and to is".split(" "));
const mots = (s) => s.normalize("NFD").replace(/\p{M}/gu, "").replace(/([a-z\d])([A-Z])/g, "$1 $2").toLowerCase().match(/[a-z]+|\d+/g) || [];
const FORMES = [
  [/^\W*([-=*_─═~#])\1{3,}|([-=*_─═~#])\2{5,}/, "séparateur : retire-le"],
  [/^(arrange|act|assert|given|when|then|préparation|préparer|agir|vérifier|vérification|étape \d+)\s*[:.]?$/i, "étiquette : retire-la"],
  [/\b(TODO|FIXME|XXX|HACK)\b(?!.*https:\/\/)/, "« à faire » sans lien : fais-le, ou mets le lien de l'issue"],
  [/\bPR ?#?\d+|\(#\d+\)/, "numéro de PR : garde la contrainte, l'histoire est dans git"],
  [/^@(param|returns?|throws|type|typedef)\b\s*[\w.[\]]*$/, "balise vide : retire-la"],
  [/^(?:(?:var|let|const|return|throw|await|public|private|static|import|using|if|for|foreach|while)\b(?! ?:).*(?:\S;|\{)|[\w.]+\(.*\);|[\w.]+ [+-]?= .*\S;|\})$/, "code en commentaire : retire-le, il est dans git"],
];
function formes(f, lignes, tous) {
  for (const [du, au] of tous) {
    if (au - du + 1 > (du <= 2 ? ENTETE : LIGNES)) dire(f, du, "commentaire de " + (au - du + 1) + " lignes, " + LIGNES + " au plus : garde la contrainte et sa raison");
    const textes = lignes.slice(du - 1, au).map((l) => l.replace(/^\uFEFF?\s*(?:\/\/+|\/\*+|\*+(?!\/)|<!--|<#|#+)?\s?/, "").replace(/\s*(?:\*\/|-->|#>)\s*$/, "").trim());
    textes.forEach((t, i) => { for (const [forme, quoi] of FORMES) if (forme.test(t)) dire(f, du + i, quoi); });
    const dit = mots(textes.join(" ")).filter((m) => !VIDES.has(m)), suivant = new Set(mots(lignes[au] || ""));
    if (dit.length && dit.length <= 6 && dit.every((m) => suivant.has(m))) dire(f, du, "répète la ligne suivante : retire-le");
  }
}
for (const f of git("ls-files", "-z").split("\0")) {
  if (f === moi || !debut(f) || /palworld-donnees\.js$/.test(f)) continue;
  let lignes; try { lignes = readFileSync(depot + "/" + f, "utf8").split(/\r?\n/); } catch { continue; }
  formes(f, lignes, blocs(f, lignes));
}

const ECRANS = /^(site\/[^/]+\.html|site\/worker\.js|app\/ui\/index\.html)$/;
const LITTERAUX = /"((?:[^"\\]|\\.)*)"|'((?:[^'\\]|\\.)*)'|`((?:[^`\\]|\\.)*)`|(?:^|>)([^<>{}"`]+)(?=<|$)/g;
const longueurs = (l) => /^\s*(\/\/|\/\*|\*|<!--)/.test(l) ? [] : [...l.matchAll(LITTERAUX)].map((m) => (m[1] ?? m[2] ?? m[3] ?? m[4]).trim())
  .filter((t) => /(\p{L}{2,}[\s,.’']+){6}/u.test(t) && !/[{};<>]|=/.test(t)).map((t) => t.length);
function blocs(f, lignes) {
  const signe = debut(f), tous = [];
  let fin = "", du = 0;
  if (signe) [...lignes, ""].forEach((l, i) => {
    const dedans = fin || signe.test(l);
    if (dedans && !du) du = i + 1;
    if (!dedans && du) { tous.push([du, i]); du = 0; }
    if (!fin) fin = /^\s*<#/.test(l) ? "#>" : !BARRES.test(f) ? "" : /^\s*\/\*/.test(l) ? "*/" : /^\s*<!--/.test(l) ? "-->" : "";
    if (fin && l.includes(fin)) fin = "";
  });
  return tous;
}
function voir(f, endroits, deplacees) {
  if (!ECRANS.test(f)) return;
  let lignes; try { lignes = readFileSync(depot + "/" + f, "utf8").split(/\r?\n/); } catch { return; }
  const tous = blocs(f, lignes);
  for (const { n, ajouts, retraits } of endroits) {
    const deja = Math.max(TEXTE, ...retraits.flatMap(longueurs));
    ajouts.forEach((l, i) => {
      if (deplacees.has(l.trim()) || tous.some(([du, au]) => n + i >= du && n + i <= au)) return;
      for (const t of longueurs(l)) if (t > deja) dire(f, n + i, "texte affiché de " + t + " caractères, " + TEXTE + " au plus : raccourcis, ou coupe en étapes");
    });
  }
}
// Un prix dit chez qui on paie : sans « Cloudflare », on croit que c'est Cloudex.
const PRIX = /factur|carte bancaire|moyen de paiement|€|\$ par (?:Go|an|mois)/;
for (const f of ["README.md", ...git("ls-files", "site/*.html", "app/ui/index.html").split("\n").filter(Boolean)]) {
  const texte = readFileSync(depot + "/" + f, "utf8").replace(/^[ \t]*\/\/.*$/gm, "").replace(/<\/?(?:a|b|i|em|span|strong)\b[^<>\n]*>/g, (b) => " ".repeat(b.length));
  for (const m of texte.matchAll(f.endsWith(".md") ? /(?:.+\n?)+/g : /[^"`<>]+/g))
    if (PRIX.test(m[0]) && !m[0].includes("Cloudflare")) dire(f, texte.slice(0, m.index).split("\n").length, "prix sans « Cloudflare » : dis chez qui on paie, dans la même phrase");
}

let depart = process.argv[3];
if (!depart) try { depart = git("merge-base", "HEAD", "origin/main").trim(); } catch { console.log("Longueur des ajouts non vérifiée : origin/main introuvable"); }
if (depart) {
  const fichiers = new Map(), deplacees = new Set();
  let f = "", endroit = null;
  for (const l of git("diff", "-U0", "--no-color", "--no-ext-diff", "--src-prefix=a/", "--dst-prefix=b/", "-M", depart).split("\n")) {
    if (l.startsWith("diff --git ")) { f = ""; endroit = null; }
    else if (!f && l.startsWith("+++ b/")) f = l.slice(6).trim();
    else if (l.startsWith("@@ ")) { endroit = { n: +/\+(\d+)/.exec(l)[1], ajouts: [], retraits: [] }; if (f) fichiers.set(f, [...(fichiers.get(f) || []), endroit]); }
    else if (endroit && l[0] === "+") endroit.ajouts.push(l.slice(1).replace(/\r$/, ""));
    else if (endroit && l[0] === "-") { endroit.retraits.push(l.slice(1)); if (l.trim().length > 12) deplacees.add(l.slice(1).trim()); }
  }
  for (const [nom, endroits] of fichiers) if (nom !== moi) voir(nom, endroits, deplacees);
}
if (fautes) process.exit(1);
console.log("OK    commentaires, consignes et textes" + (depart ? ", ajouts depuis " + depart.slice(0, 8) : ""));
