// Coupe un banc de navigateur (surtout de l'attente) en morceaux lancés ensemble : quatre au plus, moins
// quand la machine est déjà prise (le VPS porte d'autres projets, et y ajouter des navigateurs fait tout
// échouer). Sans PARTIE (« numéro/nombre »), il se relance et réunit les sorties ; avec, il ne joue que
// les cas dont c'est le tour. Un cas indépendant se place derrière tour() ; sinon chaque morceau le joue.
import { spawn } from "node:child_process";
import { availableParallelism, loadavg } from "node:os";

const [numero, nombre] = (process.env.PARTIE || "-1/0").split("/").map(Number);
export const partie = numero;
let cas = 0;
export const tour = () => cas++ % nombre === partie;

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
  console.log("\n" + bons + " réussis, " + rates + " en échec" + (casse && !rates ? ", un morceau s'est arrêté en route" : ""));
  process.exit(casse ? 1 : 0);
}
