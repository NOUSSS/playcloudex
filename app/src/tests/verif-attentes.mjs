// Une attente à durée limitée dont personne ne lit l'issue : « await Task.WhenAny(…); » seul sur sa
// ligne continue comme si la tâche attendue avait fini, même quand c'est le délai qui a gagné
// (EnvoyerEnJeu envoyait ainsi un monde que le serveur n'avait pas fini d'enregistrer).
// Usage : node verif-attentes.mjs <dossier app/src>
import { readFileSync, readdirSync } from "node:fs";
const dossier = process.argv[2];
let fautes = 0;
for (const nom of readdirSync(dossier).filter((n) => n.endsWith(".cs")).sort()) {
  readFileSync(dossier + "/" + nom, "utf8").split("\n").forEach((ligne, i) => {
    if (/^\s*await\s+Task\.WhenAny\s*\(/.test(ligne)) {
      console.log(nom + ":" + (i + 1) + " : résultat de Task.WhenAny ignoré (garde-le et regarde qui a fini)");
      fautes++;
    }
  });
}
process.exit(fautes ? 1 : 0);
