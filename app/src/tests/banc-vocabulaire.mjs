// Banc du vocabulaire : le mot « relais » ne s'écrit pas dans un texte montré à l'hôte ou aux joueurs
// (choix du propriétaire : « Passer la main » / « Prendre la main », et « adresse » pour le tunnel).
// Il lit les phrases entre guillemets de Cloudex.cs et de la page de l'appli ; les écrans réservés à
// l'admin (création, emplacements) sont permis, par le début exact de leur texte. Aucun réseau.
// Usage : node banc-vocabulaire.mjs <dépôt>
import { readFileSync } from "node:fs";
const depot = process.argv[2];
// Écrans de l'admin seulement : début de la phrase permise.
const admin = [
  ", par le relais",
  "Enregistrement du serveur (il prend un emplacement du relais)",
  " » prend un emplacement du relais",
  "Il prend un emplacement du relais",
  " Il prend un emplacement du relais",
  "Plus aucun emplacement libre sur le relais",
  "Réservation d’un emplacement du relais",
  ", et son emplacement du relais se libère",
];
let phrases = 0, rates = 0;
for (const fichier of ["app/src/Cloudex.cs", "app/ui/index.html", "app/src/navigateur/hote-factice.js"]) {
  const lignes = readFileSync(depot + "/" + fichier, "utf8").split("\n");
  lignes.forEach((ligne, i) => {
    if (/^\s*(\/\/|\*|\/\*)/.test(ligne)) return;   // commentaire
    for (const m of ligne.matchAll(/"((?:[^"\\]|\\.)*)"/g)) {
      const texte = m[1];
      if (!/relais/i.test(texte) || !/\s/.test(texte.trim())) continue;   // une phrase, pas un nom de champ
      phrases++;
      if (admin.some((a) => texte.startsWith(a))) continue;
      rates++;
      console.log("ECHEC " + fichier + ":" + (i + 1) + " « " + texte + " »");
    }
  });
}
console.log("\n" + phrases + " phrase(s) avec « relais », dont " + rates + " hors des écrans de l'admin");
process.exit(rates ? 1 : 0);
