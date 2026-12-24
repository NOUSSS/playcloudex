// Ce qui publie une génération sans partir du dossier de ce PC (plugins, réglages, retour à une
// sauvegarde) passerait devant une partie que ce PC n'a pas encore envoyée (synchro.EnvoiEnAttente) :
// chacune de ces portes doit la tester avant de réserver le serveur. Lu dans le source, sans rien lancer.
// Usage : node verif-gardes.mjs <dépôt>
import { readFileSync } from "node:fs";
const cs = ["Cloudex.cs", "Reglages.cs", "Reparation.cs"].map((f) => readFileSync(process.argv[2] + "/app/src/" + f, "utf8")).join("\n");
const portes = ["async void MajPluginsSeule()", "async void ChangerReglages(Dictionary<string, object> message)", "async Task<string> FaireRetour(string id)", "public bool PartieAEnvoyer(long generation)"];
let fautes = 0;
for (const porte of portes) {
  const debut = cs.indexOf("        " + porte);
  const fin = debut < 0 ? -1 : cs.indexOf("\n        }", debut);   // fin de la méthode : accolade à son niveau
  if (fin < 0) { console.log("ECHEC " + porte + " : introuvable"); fautes++; continue; }
  const bon = cs.slice(debut, fin).match(/\bsync(hro)?\.EnvoiEnAttente/);
  console.log((bon ? "OK    " : "ECHEC ") + porte + (bon ? "" : " : ne teste pas synchro.EnvoiEnAttente"));
  if (!bon) fautes++;
}
process.exit(fautes ? 1 : 0);
