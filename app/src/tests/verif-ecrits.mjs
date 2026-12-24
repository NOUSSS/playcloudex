// Ce qu'on écrit reste court et ne raconte pas d'où ça vient. Partout : ni qui l'a demandé, ni date, dans les commentaires et les
// consignes ; pas d'ancien nom du projet. Dans ce que la branche ajoute : commentaires et textes affichés courts.
// Usage : node verif-ecrits.mjs <dépôt> [commit de départ, sinon là où la branche quitte origin/main]
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
const depot = process.argv[2], LIGNES = 3, ENTETE = 12, TEXTE = 150;
const git = (...a) => execFileSync("git", ["-C", depot, ...a], { maxBuffer: 1 << 28, stdio: ["ignore", "pipe", "ignore"] }).toString();
let fautes = 0;
const dire = (f, n, quoi) => { console.log("ECHEC " + f + ":" + n + " : " + quoi); fautes++; };

const DIESE = /\.(ps1|sh|py|yml)$/, BARRES = /\.(cs|js|mjs|java|rs|html|css)$/;
const debut = (f) => DIESE.test(f) ? /^\s*#(?!!)/ : BARRES.test(f) ? /^\s*(\/\/|\/\*|<!--)/ : null;
const commentaire = (f, l) => f.endsWith(".md") ? l : ((DIESE.test(f) ? /(?:^|\s)#(?!!).*/ : /(?:^|\s)(?:\/\/|\/\*|<!--).*|^\s*\*.*/).exec(l) || [""])[0];
const DATE = /\b\d{1,2}\/\d{1,2}\/20\d\d\b|\b(?:le|du|au|depuis) \d{1,2}\/\d{1,2}\b/;
const DEMANDEUR = /\bnouss\b/, ANCIENS = /survie-?gifi|sons of the forest/i;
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

const ECRANS = /^(site\/[^/]+\.html|site\/worker\.js|app\/ui\/index\.html)$/;
const LITTERAUX = /"((?:[^"\\]|\\.)*)"|'((?:[^'\\]|\\.)*)'|`((?:[^`\\]|\\.)*)`|(?:^|>)([^<>{}"`]+)(?=<|$)/g;
const longueurs = (l) => /^\s*(\/\/|\/\*|\*|<!--)/.test(l) ? [] : [...l.matchAll(LITTERAUX)].map((m) => (m[1] ?? m[2] ?? m[3] ?? m[4]).trim())
  .filter((t) => /(\p{L}{2,}[\s,.’']+){6}/u.test(t) && !/[{};<>]|=/.test(t)).map((t) => t.length);
// ajouts et retraits : les lignes d'un même endroit de la branche ; n, la première ajoutée.
function voir(f, n, ajouts, retraits) {
  const signe = debut(f);
  const avant = signe ? retraits.filter((l) => signe.test(l)).length : 0;
  let suite = 0, ouvert = "";
  if (signe) [...ajouts, ""].forEach((l, i) => {
    if (ouvert || signe.test(l)) {
      suite++;
      if (!ouvert && BARRES.test(f)) ouvert = /^\s*\/\*/.test(l) ? "*/" : /^\s*<!--/.test(l) ? "-->" : "";
      if (ouvert && l.includes(ouvert)) ouvert = "";
      return;
    }
    const premiere = n + i - suite;
    if (suite > (premiere <= 2 ? ENTETE : LIGNES) && suite > avant) dire(f, premiere, "commentaire de " + suite + " lignes, " + LIGNES + " au plus : seulement ce que le code ne dit pas");
    suite = 0;
  });
  if (!ECRANS.test(f)) return;
  const deja = Math.max(TEXTE, ...retraits.flatMap(longueurs));
  ajouts.forEach((l, i) => { for (const t of longueurs(l)) if (t > deja) dire(f, n + i, "texte affiché de " + t + " caractères, " + TEXTE + " au plus : raccourcis, ou coupe en étapes"); });
}
let depart = process.argv[3];
if (!depart) try { depart = git("merge-base", "HEAD", "origin/main").trim(); } catch { console.log("Longueur des ajouts non vérifiée : origin/main introuvable"); }
if (depart) {
  let f = "", n = 0, ajouts = [], retraits = [];
  const finir = () => { if (ajouts.length && f !== moi) voir(f, n, ajouts, retraits); ajouts = []; retraits = []; };
  for (const l of git("diff", "-U0", "--no-color", "--no-ext-diff", "-M", depart).split("\n")) {
    if (l.startsWith("diff --git ")) { finir(); f = ""; }
    else if (!f && l.startsWith("+++ b/")) f = l.slice(6).trim();
    else if (l.startsWith("@@ ")) { finir(); n = +/\+(\d+)/.exec(l)[1]; }
    else if (f && l[0] === "+") ajouts.push(l.slice(1).replace(/\r$/, ""));
    else if (f && l[0] === "-") retraits.push(l.slice(1));
  }
  finir();
}
if (fautes) process.exit(1);
console.log("OK    commentaires, consignes et textes" + (depart ? ", ajouts depuis " + depart.slice(0, 8) : ""));
