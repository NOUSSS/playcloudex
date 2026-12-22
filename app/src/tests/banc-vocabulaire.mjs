// Banc du vocabulaire : le mot « relais » ne s'écrit pas dans un texte montré à l'hôte ou aux joueurs
// (choix du propriétaire : « Passer la main » / « Prendre la main », et « adresse » pour le tunnel).
// Il lit les phrases entre guillemets de l'appli et de sa page, écrans de l'admin compris. Aucun réseau.
// Usage : node banc-vocabulaire.mjs <dépôt>
import { readFileSync } from "node:fs";
const depot = process.argv[2];
let rates = 0;
for (const fichier of ["app/src/Cloudex.cs", "app/src/Creation.cs", "app/ui/index.html", "app/src/navigateur/hote-factice.js"]) {
  const lignes = readFileSync(depot + "/" + fichier, "utf8").split("\n");
  lignes.forEach((ligne, i) => {
    if (/^\s*(\/\/|\*|\/\*)/.test(ligne)) return;   // commentaire
    for (const m of ligne.matchAll(/"((?:[^"\\]|\\.)*)"/g)) {
      const texte = m[1];
      if (!/relais/i.test(texte) || !/\s/.test(texte.trim())) continue;   // une phrase, pas un nom de champ
      rates++;
      console.log("ECHEC " + fichier + ":" + (i + 1) + " « " + texte + " »");
    }
  });
}
console.log("\n" + rates + " phrase(s) avec « relais »");
process.exit(rates ? 1 : 0);
