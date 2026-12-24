// Coupe un banc de navigateur en morceaux lancés ensemble : quatre au plus, moins quand la machine est déjà
// prise. Sans PARTIE (« numéro/nombre »), il se relance et réunit les sorties ; avec, il ne joue que les cas
// dont c'est le tour. Un cas indépendant se place derrière tour() ; sinon chaque morceau le joue.
// CAS=<mot> ne joue que les cas dont le code, titre compris, contient ce mot : pour en reprendre un seul.
import { spawn } from "node:child_process";
import { readFileSync } from "node:fs";
import { availableParallelism, loadavg } from "node:os";

const [numero, nombre] = (process.env.PARTIE || "-1/0").split("/").map(Number);
export const partie = numero;
let cas = 0;
const mot = (process.env.CAS || "").toLowerCase();
const lignes = mot ? readFileSync(process.argv[1], "utf8").toLowerCase().split("\n") : [];
// Le cas va de son titre (« // ---- ») ou de son tour() jusqu'au tour() suivant.
function vise() {
  const ici = +/:(\d+):\d+\)?$/.exec(new Error().stack.split("\n")[3])[1] - 1, borne = (l) => /\btour\(\)/.test(l);
  let debut = ici, fin = ici + 1;
  while (debut > 0 && !borne(lignes[debut - 1]) && !/^\s*\/\/ ----/.test(lignes[debut])) debut--;
  if (!/^\s*\/\/ ----/.test(lignes[debut])) debut = ici;
  while (fin < lignes.length && !borne(lignes[fin])) fin++;
  return lignes.slice(debut, fin).join("\n").includes(mot);
}
export const tour = () => (!mot || vise()) && cas++ % nombre === partie;

export async function enMorceaux() {
  if (partie >= 0) return;
  // Arrêté en route (verifier.sh quand un autre banc échoue) : les morceaux ferment leur navigateur et leur serveur.
  const enfants = [];
  for (const signal of ["SIGTERM", "SIGINT"]) process.once(signal, () => { for (const e of enfants) e.kill(); process.exit(1); });
  const parties = Math.max(1, Math.min(4, Math.round(availableParallelism() - loadavg()[0])));
  const morceaux = await Promise.all(Array.from({ length: parties }, (_, i) => new Promise((fini) => {
    const e = spawn(process.execPath, process.argv.slice(1), { env: { ...process.env, PARTIE: i + "/" + parties }, stdio: ["ignore", "pipe", "inherit"] });
    enfants.push(e);
    let texte = ""; e.stdout.setEncoding("utf8").on("data", (d) => { texte += d; });
    e.on("close", (code) => fini({ texte, code }));
  })));
  let bons = 0, rates = 0, casse = false;
  for (const { texte, code } of morceaux) {
    const bilan = /\n(\d+) réussis, (\d+) en échec\n$/.exec(texte);
    process.stdout.write(bilan ? texte.slice(0, bilan.index + 1) : texte);
    if (bilan) { bons += +bilan[1]; rates += +bilan[2]; }
    if (!bilan || code) casse = true;
  }
  if (mot && !casse && !bons) { console.log("Aucun cas ne contient « " + process.env.CAS + " »"); process.exit(1); }
  console.log("\n" + bons + " réussis, " + rates + " en échec" + (casse && !rates ? ", un morceau s'est arrêté en route" : ""));
  process.exit(casse ? 1 : 0);
}
