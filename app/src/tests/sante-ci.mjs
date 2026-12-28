// La CI de main va-t-elle bien ? Lancé sur chaque PR (.github/workflows/sante.yml), car personne ne regarde main.
// Deux défauts : un workflow qui échoue deux fois de suite, ou redevenu lent. Le plus rapide des cinq derniers passages
// compte : une machine lente ne suffit pas à échouer, et un seul passage rapide après la réparation suffit à réussir.
// Usage : GITHUB_TOKEN=<jeton> node sante-ci.mjs <propriétaire/dépôt> [date ISO : la CI telle qu'elle était alors]
const [depot, date] = process.argv.slice(2);
// Durée permise au plus long de ses jobs, en secondes ; l'attente d'une machine n'y est pas. Les bancs que les
// publications relancent ne comptent que dans verifier.yml.
const LIMITES = { "verifier.yml": 75, "version.yml": 290, "publier-appli.yml": 90, "parcours-firefox.yml": 180 };
const SANS_BLOQUER = ["parcours-firefox.yml"];   // rouge ici, mais les autres PR fusionnent et publient quand même

const lire = async (chemin, essai = 1) => {
  const r = await fetch("https://api.github.com/repos/" + depot + "/actions/" + chemin, {
    headers: { Accept: "application/vnd.github+json", ...(process.env.GITHUB_TOKEN ? { Authorization: "Bearer " + process.env.GITHUB_TOKEN } : {}) },
    signal: AbortSignal.timeout(20000),
  }).catch((e) => ({ status: e.message }));
  if (!r.ok && essai < 3) { await new Promise((ok) => setTimeout(ok, 5000 * essai)); return lire(chemin, essai + 1); }
  if (!r.ok) throw new Error("GitHub répond " + r.status + " pour " + chemin);
  return r.json();
};
const plusLongJob = async (passage) => Math.max(...(await lire("runs/" + passage.id + "/jobs?per_page=100")).jobs
  .filter((j) => j.conclusion === "success" && !j.name.startsWith("bancs / ")).map((j) => (Date.parse(j.completed_at) - Date.parse(j.started_at)) / 1000));

let defauts = 0;
for (const [workflow, limite] of Object.entries(LIMITES)) {
  const { workflow_runs } = await lire("workflows/" + workflow + "/runs?branch=main&status=completed&per_page=50" + (date ? "&created=" + encodeURIComponent("<" + date) : ""));
  // La branche « main » d'un fork porte le même nom.
  const passages = workflow_runs.filter((p) => p.event !== "pull_request" && ["success", "failure", "timed_out", "startup_failure"].includes(p.conclusion));
  if (passages.length > 1 && passages.slice(0, 2).every((p) => p.conclusion !== "success")) {
    defauts++;
    console.log("ECHEC " + workflow + " : ses deux derniers passages sur main ont échoué, rien n'en sort plus. " + passages[0].html_url
      + "\n      Pas la faute de cette PR. Cherche une PR ouverte qui le répare, sinon ouvre-la ; " + (SANS_BLOQUER.includes(workflow) ? "cet échec n'empêche ni de fusionner ni de publier" : "elle seule peut fusionner malgré cet échec") + ". Déjà réparé : il repart au prochain changement qui le lance.");
  }
  const durees = await Promise.all(passages.filter((p) => p.conclusion === "success").slice(0, 5).map(plusLongJob));
  if (durees.length === 5 && Math.min(...durees) > limite) {
    defauts++;
    console.log("ECHEC " + workflow + " : son plus long job sur main prend au moins " + Math.min(...durees) + " s, limite " + limite + " s."
      + "\n      Pas la faute de cette PR, mais à réparer dans une autre, s'il n'y en a pas déjà une. Coupe une attente réelle (avance l'horloge) ou lance en même temps ce qui se suit ; ne monte la limite que si rien ne se coupe.");
  } else console.log("OK    " + workflow + " : plus long job des derniers passages, " + durees.join(", ") + " s (limite " + limite + ")");
}
process.exit(defauts ? 1 : 0);
