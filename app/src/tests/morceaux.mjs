// Coupe un banc de navigateur en morceaux lancés ensemble : trois par cœur, douze au plus, car un cas passe
// presque tout son temps à attendre. Chacun prend le premier cas que personne n'a pris (un fichier par cas, dans PRIS).
// PARTIE (« numéro/nombre ») sans PRIS : partage fixe, pour rejouer un morceau à la main.
// Un cas indépendant se place derrière tour() ; sinon chaque morceau le joue.
// CAS=<mot> ne joue que les cas dont le code, titre compris, contient ce mot : pour en reprendre un seul.
import { spawn } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { availableParallelism, tmpdir } from "node:os";
import { join } from "node:path";

const [numero, nombre] = (process.env.PARTIE || "-1/0").split("/").map(Number);
const PRIS = process.env.PRIS;
export const partie = numero;
let cas = 0;
const mot = (process.env.CAS || "").toLowerCase();
const lignes = mot ? readFileSync(process.argv[1], "utf8").toLowerCase().split("\n") : [];
// Un cas commence après l'accolade qui ferme le précédent : son titre et sa boucle, écrits avant tour(), sont à lui.
const debut = (i) => { while (i > 0 && !/^\s*\}\s*$/.test(lignes[i - 1])) i--; return i; };
function vise() {
  const ici = +/:(\d+):\d+\)?$/.exec(new Error().stack.split("\n")[3])[1] - 1;
  const suivant = lignes.findIndex((l, i) => i > ici && /\btour\(\)/.test(l));
  return lignes.slice(debut(ici), suivant < 0 ? undefined : debut(suivant)).join("\n").includes(mot);
}
export const tour = () => {
  if (mot && !vise()) return false;
  const n = cas++;
  if (!PRIS) return n % nombre === partie;
  try { writeFileSync(join(PRIS, String(n)), "", { flag: "wx" }); return true; }
  catch (e) { if (e.code === "EEXIST") return false; throw e; }
};

export async function enMorceaux() {
  if (partie >= 0) return;
  // Arrêté en route (verifier.sh quand un autre banc échoue) : les morceaux ferment leur navigateur et leur serveur.
  const enfants = [], pris = mkdtempSync(join(tmpdir(), "morceaux-"));
  process.once("exit", () => rmSync(pris, { recursive: true, force: true }));
  for (const signal of ["SIGTERM", "SIGINT"]) process.once(signal, () => { for (const e of enfants) e.kill(); process.exit(1); });
  const parties = Math.min(12, 3 * availableParallelism());
  const morceaux = await Promise.all(Array.from({ length: parties }, (_, i) => new Promise((fini) => {
    const e = spawn(process.execPath, process.argv.slice(1), { env: { ...process.env, PARTIE: i + "/" + parties, PRIS: pris }, stdio: ["ignore", "pipe", "inherit"] });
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
