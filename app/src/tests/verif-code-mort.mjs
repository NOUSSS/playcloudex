// Ce qui ne sert plus ou existe en double, lu dans les sources sans rien lancer : un nom que rien n'appelle, une fonction
// recopiée dans un autre fichier, un message que personne n'écoute. Un échec dit quoi faire.
// EN_DOUBLE range les copies encore là : la liste ne fait que rétrécir.
// Usage : node verif-code-mort.mjs <dépôt>
import { existsSync, readFileSync, readdirSync } from "node:fs";
const depot = process.argv[2];
const tous = (dossier, fin) => !existsSync(depot + "/" + dossier) ? [] : readdirSync(depot + "/" + dossier, { withFileTypes: true }).flatMap((e) =>
  e.isDirectory() ? (/^(node_modules|target|outils|refonte)$/.test(e.name) ? [] : tous(dossier + "/" + e.name, fin)) : fin.test(e.name) ? [dossier + "/" + e.name] : []);
// Un nom cité seulement dans un commentaire ne sert à rien.
const lire = (f) => readFileSync(depot + "/" + f, "utf8").replace(/\r\n/g, "\n").replace(/\/\*[^*]*(?:\*(?!\/)[^*]*)*\*\/|(^|\s)\/\/ .*$/gm, "$1").replace(/data:[\w/+-]+;base64,[\w+/=]+/g, "").replace(/\n( *)struct \w+\n\1\{\n[^]*?\n\1\}/g, "");   // structures dictées par Windows
const lus = (liste) => new Map(liste.map((f) => [f, lire(f)]));
let fautes = 0;
const dire = (nom, trouves, quoi) => { console.log((trouves.length ? "ECHEC " : "OK    ") + nom + (trouves.length ? " : " + quoi + "\n        " + trouves.join("\n        ") : "")); fautes += trouves.length; };

const estEssai = (f) => /^app\/src\/(tests|mesures|navigateur)\//.test(f);
const cs = lus(tous("app/src", /\.cs$/).filter((f) => !estEssai(f)));
const js = lus([...tous("app/src", /\.m?js$/), ...tous("site", /\.(m?js|html)$/), ...tous("app/ui", /\.(js|html)$/)].filter((f) => !/\.min\.|\/ooz/.test(f)));
const java = lus(tous("app/src", /\.java$/));

// ---------- noms que rien n'appelle ----------
function morts(sources, declarations) {
  const compte = new Map(), r = [];
  for (const s of sources.values()) for (const [m] of s.matchAll(/[A-Za-z_$][\w$]*/g)) compte.set(m, (compte.get(m) || 0) + 1);
  for (const [f, s] of sources) for (const d of declarations) for (const m of s.matchAll(d)) if (compte.get(m[1]) === 1) r.push(f + " : " + m[1]);
  return r;
}
// Appelés par Windows ou par Paper, jamais par le code.
const DEHORS = new Set("Main main onEnable onDisable onLoad onCommand onTabComplete".split(" "));
const vivants = (l) => l.filter((x) => !DEHORS.has(x.split(" : ")[1]));
const RETIRER = "retire-les (s'ils servent hors du code, range le nom dans DEHORS)";
dire("C# : rien d'inutilisé", vivants(morts(cs, [/^ {4,12}(?:(?:public|private|internal|static|async|readonly|const|volatile) )+(?!override|class|partial|extern)[\w<>\[\],. ]+? (\w+)(?=\(| =|;)/gm, /^ {8}(?:void|bool|string|int|long|Task(?:<[^\n(]*>)?) (\w+)\(/gm])), RETIRER);
dire("JavaScript : rien d'inutilisé", vivants(morts(js, [/\bfunction\*? (\w+)\(/g, /^ *(?:export )?(?:const|let) (\w+) = /gm])), RETIRER);
dire("Java : rien d'inutilisé", vivants(morts(java, [/(?<!@EventHandler[^\n]*\n(?: *@[^\n]*\n)*)^ {4}(?:(?:public|private|protected|static|final) )*(?!return|new|record|class|enum|interface)[\w<>\[\],.?]+ (\w+)(?=\(| = )/gm])), RETIRER);

// ---------- messages et ordres que personne n'écoute ----------
const local = js.get("app/ui/index.html"), pages = [...js].filter(([f]) => f.startsWith("site/")).map((x) => x[1]).join("\n"), code = [...cs.values()].join("\n");
const noms = (s, r) => [...new Set([...s.matchAll(r)].map((m) => m[1]))], cite = (s, x) => new RegExp('"' + x + '\\\\?"').test(s);
const recus = noms(code.slice(code.indexOf("void MessageRecu(")).split("\n        }\n")[0], /\n {16}case "(\w+)":/g), ordres = noms(code, /\bordres\["(\w+)"\] =/g);
const sourds = [
  ...recus.filter((x) => !cite(local, x)).map((x) => "MessageRecu attend « " + x + " », que app/ui n'envoie pas"),
  ...noms(local, /\baction: "(\w+)"/g).filter((x) => !cite(code, x)).map((x) => "app/ui envoie « " + x + " », que l'appli ne lit pas"),
  ...noms(code, /"type", "(\w+)"/g).filter((x) => !/_text$/.test(x) && !cite(local, x) && !cite(pages, x)).map((x) => "l'appli envoie « " + x + " », qu'aucune page ne lit"),
  ...noms(local, /\.type === "(\w+)"/g).filter((x) => !cite(code, x)).map((x) => "app/ui attend « " + x + " », que l'appli n'envoie pas"),
  ...ordres.filter((x) => !cite(pages, x)).map((x) => "l'ordre « " + x + " » n'est demandé par aucune page du site"),
  ...noms(pages, /\bordre\("(\w+)"/g).filter((x) => !ordres.includes(x)).map((x) => "le site demande « " + x + " », ordre inconnu de l'appli")];
dire("messages et ordres (" + (recus.length + ordres.length) + ")", recus.length > 40 && ordres.length > 40 ? sourds : ["rien trouvé : la façon de les déclarer a changé"], "retire celui qui ne sert plus, ou écris l'autre bout");

// ---------- fonctions recopiées ----------
const EN_DOUBLE = new Set(`
  worker/cloudex-serveurs.js dossierMonde = worker/mcp-monde.js dossierMonde
  site/gestion.html comparer = site/utilitaire.html comparer
  site/index.html couleur = site/serveur.html couleur
  site/index.html ici = site/serveur.html ici
  site/index.html cle = site/serveur.html cle
  site/index.html el = site/liste.html el = site/serveur.html el
  site/index.html ilYa = site/serveur.html ilYa
  site/index.html duree = site/serveur.html duree
  site/index.html tetes = site/serveur.html tetes
  site/index.html ouvrir = site/serveur.html ouvrir
  site/serveur.html chargerPoliceMcBulle = site/utilitaire.html chargerPoliceMcBulle
  site/serveur.html image = site/utilitaire.html image
  site/serveur.html dessinerBulleMc = site/utilitaire.html dessinerBulleMc
  site/serveur.html largeur = site/utilitaire.html largeur
  site/serveur.html teinte = site/utilitaire.html teinte
  site/serveur.html teinter = site/utilitaire.html teinter
  site/serveur.html quart = site/utilitaire.html quart
  site/serveur.html habillerBulleMc = site/utilitaire.html habillerBulleMc
  site/serveur.html poser = site/utilitaire.html poser
  garde/Garde.java reprendreCode = pvp/src/com/cloudex/pvp/Garde.java reprendreCode
  plugin/src/main/java/com/cloudex/cloudex/Cloudex.java console = pvp/src/com/cloudex/pvp/Garde.java console
`.trim().split(/\n */));
const encore = new Set();
// La même fonction dans deux fichiers : une correction n'en change qu'une. `source` : ce qui les réunirait.
function copies(sources, debut) {
  const vus = new Map();
  for (const [f, s] of sources) for (const m of s.matchAll(debut)) {
    const fin = s.indexOf("\n" + m[1] + "}", m.index), ligne = s.indexOf("\n", m.index + 1);
    const corps = (fin < 0 || /\}[;,]?$/.test(s.slice(m.index, ligne)) ? s.slice(m.index, ligne) : s.slice(m.index, fin)).replace(m[2], "").replace(/\b(?:async|export|public|private|static|final|internal) /g, "").replace(/\s+/g, " ").trim();
    if (corps.length < 160) continue;
    if (!vus.has(corps)) vus.set(corps, []);
    vus.get(corps).push([f, m[2]]);
  }
  return [...vus.values()].filter((l) => new Set(l.map((x) => x[0])).size > 1).map((l) => l.map((x) => x[0].replace("app/src/", "") + " " + x[1]).sort().join(" = "))
    .filter((x) => !EN_DOUBLE.has(x) || !encore.add(x));
}
const UNE = "garde-en une seule, importée ou servie par commun.html";
dire("C# : aucune méthode recopiée", copies(cs, /^( {8})(?:\w[\w<>\[\],]* )+(\w+)\([^;\n]*$/gm), "garde-en une seule, dans la classe qui s'en occupe");
dire("JavaScript : aucune fonction recopiée", copies(js, /^( *)(?:export )?(?:async )?(?:function\*? |const )(\w+)(?= = (?:async )?\(|\()/gm), UNE);
dire("Java : aucune méthode recopiée", copies(java, /^( {4})(?:\w[\w<>\[\],.?]* )+(\w+)\([^;\n]*\{$/gm), "garde-en une seule");
dire("EN_DOUBLE à jour", [...EN_DOUBLE].filter((x) => !encore.has(x)), "ces copies n'existent plus, retire-les de la liste");
if (fautes) { console.log(fautes + " en échec"); process.exit(1); }
