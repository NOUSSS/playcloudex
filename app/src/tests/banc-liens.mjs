// Banc des liens que l'appli accepte d'ouvrir (OuvrirLien, Cloudex.cs) : le filtre est lu dans le
// source C# et essayé sur les adresses que fabrique la page (app/ui/index.html). Aucun réseau.
// Usage : node banc-liens.mjs <dépôt>
import { readFileSync } from "node:fs";
const depot = process.argv[2];
const cs = readFileSync(depot + "/app/src/Cloudex.cs", "utf8");
const debut = cs.indexOf("void OuvrirLien(string url)");
const m = debut < 0 ? null : /Regex\.IsMatch\(url, @"(\^https:[^"]+)"\)/.exec(cs.slice(debut, debut + 1500));
if (!m) { console.log("ECHEC filtre d'OuvrirLien introuvable dans Cloudex.cs"); process.exit(1); }
const filtre = new RegExp(m[1]);
// Comme la page : encodeURIComponent, plus les cinq signes qu'il laisse passer.
const encoder = (nom) => encodeURIComponent(nom).replace(/[!'()*]/g, (c) => "%" + c.charCodeAt(0).toString(16).toUpperCase());
const cas = [
  [true, "https://lagon.exemple.com"],
  [true, "https://cloudex.exemple.com/petit-bois"],
  [true, "https://lagon.exemple.com#joueur/" + encoder("Kenzo92")],
  [true, "https://cloudex.exemple.com/petit-bois#joueur/" + encoder(".Xboxeur")],
  [true, "https://cloudex.exemple.com/palworld#joueur/" + encoder("Jean Michel")],
  [true, "https://palworld.exemple.com#joueur/" + encoder("Maé")],
  [true, "https://palworld.exemple.com#joueur/" + encoder("L'ami (PS5)")],
  [false, "https://lagon.exemple.com#joueur/"],
  [false, "https://lagon.exemple.com#joueur/a b"],
  [false, "https://lagon.exemple.com#joueur/x\" & calc"],
  [false, "https://lagon.exemple.com#autre/Kenzo92"],
  [false, "https://lagon.exemple.com/a/b#joueur/Kenzo92"],
  [false, "https://exemple.com#joueur/Kenzo92"],
  [false, "https://exemple.com.exemple.com/#joueur/Kenzo92"],
  [false, "http://lagon.exemple.com#joueur/Kenzo92"],
];
let ok = 0, ko = 0;
for (const [attendu, url] of cas) {
  const bon = filtre.test(url) === attendu;
  console.log((bon ? "OK   " : "ECHEC") + " " + (attendu ? "ouvert " : "refusé ") + url);
  bon ? ok++ : ko++;
}
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
