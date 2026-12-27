// Les bancs : ni attente fixe (fausses alertes sur une machine lente, temps perdu sur les autres), ni banc que rien ne
// lance. Usage : node verif-bancs.mjs <dossier app/src/tests>
import { existsSync, readFileSync, readdirSync } from "node:fs";
const dossier = process.argv[2], lire = (nom) => (existsSync(dossier + "/" + nom) ? readFileSync(dossier + "/" + nom, "utf8") : "");
const noms = readdirSync(dossier).sort(), fautes = [];

const NAVIGATEUR = "attends un état de la page avec attente.mjs (attendre, dessiner, jusqua, fixe ; laisserPasser pour prouver que rien n'arrive)";
const AILLEURS = "attends un état, dans une boucle ; si c'est impossible, dis pourquoi sur la ligne : « // délai : … »";
// L'essai Windows attend une vraie machine et un vrai serveur de jeu.
for (const nom of noms.filter((n) => /^(banc|essai)-.*\.(mjs|cs)$/.test(n) && n !== "essai-windows.mjs"))
  lire(nom).split("\n").forEach((ligne, i) => {
    const faute = (quoi) => fautes.push(nom + ":" + (i + 1) + " : attente fixe. " + quoi);
    if (/^\s*\/\//.test(ligne)) return;
    if (/\bwaitForTimeout\b/.test(ligne)) return faute(NAVIGATEUR);
    if (/\/\/ délai : \S/.test(ligne)) return;
    // Un faux serveur lent (quelques millisecondes) ou le pas d'une boucle n'est pas une attente.
    const pause = /await new Promise\(\(?\w+\)? => setTimeout\(\w+, (\d+)\)\)|\bThread\.Sleep\((\d+)\)/.exec(ligne);
    if (pause && +(pause[1] || pause[2]) >= 100 && !/\b(while|for)\b/.test(ligne)) faute(AILLEURS);
  });

const lances = (lire("verifier.sh") + lire("essais-mono.sh")).replace(/^\s*#.*$/gm, "");
for (const nom of noms) {
  const m = /^(banc|verif|essai)-(.+)\.(mjs|py|cs)$/.exec(nom);
  if (!m || m[2] === "windows") continue;
  const lance = m[3] === "cs" ? lances.includes("/" + nom) || new RegExp("^\\s*(essai|mkdir .*; compiler) " + m[2] + "\\b", "m").test(lances) : lances.includes("/" + nom) || new RegExp("^worker " + m[1] + "-" + m[2] + "\\b", "m").test(lances);
  if (!lance) fautes.push(nom + " : rien ne le lance. Ajoute-le à verifier.sh ou essais-mono.sh, ou supprime-le.");
}
for (const f of fautes) console.log(f);
if (!fautes.length) console.log("OK    aucune attente fixe, aucun banc oublié");
process.exit(fautes.length ? 1 : 0);
