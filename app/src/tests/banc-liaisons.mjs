// Banc des liaisons : tout ce qu'un Worker lit dans son environnement (env.NOM) doit être connu de
// son script de mise en ligne. Une liaison oubliée ne fait pas d'erreur à l'envoi : Cloudflare la
// retire et le Worker s'en passe en silence. Les scripts PowerShell sont lus, jamais lancés.
// Usage : node banc-liaisons.mjs <dépôt>
import { existsSync, readFileSync } from "node:fs";
const depot = process.argv[2];
const lire = (f) => readFileSync(depot + "/" + f, "utf8");
const workers = [
  // « guidee » : posés par Installation.cs seulement.
  // « essais » : noms que seuls les bancs donnent (faux Cloudflare, faux deSEC), jamais en ligne.
  { nom: "survie-gifi", sources: ["app/src/worker/survie-gifi.js", "app/src/worker/palworld.js", "app/src/worker/canal.js"], script: "app/src/worker/deployer.ps1", essais: ["API_CF", "API_DESEC", "API_DOH", "API_OAUTH"], guidee: ["VERSION", "CALCUL_A_PART"] },
  { nom: "cloudex-site", sources: ["site/worker.js"], script: "site/deployer.ps1", essais: [] },
  { nom: "cloudex-mcp", sources: ["app/src/worker/mcp.js", "app/src/worker/mcp-outils.js", "app/src/worker/mcp-monde.js"], script: "app/src/worker/deployer-mcp.ps1", essais: [], guidee: ["CALCUL_A_PART"] },
];
let ok = 0, ko = 0;
const verifie = (nom, cond) => { console.log((cond ? "OK    " : "ECHEC ") + nom); cond ? ok++ : ko++; };
for (const w of workers) {
  const ps = lire(w.script);
  const lus = new Set();
  for (const f of w.sources) for (const m of lire(f).matchAll(/\benv\.([A-Z][A-Z0-9_]*)\b/g)) lus.add(m[1]);
  // Déclarée ou envoyée par le script : name = 'NOM'.
  const declarees = new Set([...ps.matchAll(/name\s*=\s*'([A-Z][A-Z0-9_]*)'/g)].map((m) => m[1]));
  // Secrets que le script ne renvoie pas mais garde : nommés sur la ligne « # Secrets gardés : … »,
  // et keep_bindings doit alors garder les secrets.
  const ligne = /^\s*#\s*Secrets gardés\s*:(.*)$/m.exec(ps);
  const gardes = new Set(ligne ? ligne[1].match(/[A-Z][A-Z0-9_]*/g) || [] : []);
  const garde = /keep_bindings\s*=\s*@\([^)]*'secret_text'[^)]*\)/.test(ps);
  verifie(w.nom + " : le script garde les secrets (keep_bindings)", garde);
  for (const n of [...lus].sort()) {
    if (w.essais.includes(n) || w.guidee?.includes(n)) continue;
    verifie(w.nom + " : " + n + (declarees.has(n) ? " déclarée" : " gardée"), declarees.has(n) || (garde && gardes.has(n)));
  }
}
// Limiteurs (ratelimit) : un namespace_id ne sert qu'à un seul, sur tout le compte Cloudflare. Deux
// déclarations du même id avec des limites différentes : l'une écrase l'autre (vu le 21/12/2026).
const ids = new Map();
for (const w of workers) for (const m of lire(w.script).matchAll(/name\s*=\s*'([A-Z][A-Z0-9_]*)'\s*;\s*namespace_id\s*=\s*'(\d+)'/g)) {
  const deja = ids.get(m[2]);
  verifie("limiteur " + w.nom + "/" + m[1] + " : namespace " + m[2] + (deja ? " déjà pris par " + deja : " à lui seul"), !deja);
  ids.set(m[2], w.nom + "/" + m[1]);
}
// L'installation guidée (Installation.cs) monte les mêmes Workers d'après installation.json. Ce qui y
// manque exprès : l'ancienne clé partagée, le jeton DNS, et sur le site le téléchargement de l'appli.
const plan = JSON.parse(lire("app/src/worker/installation.json"));
const absentes = ["CLE", "CF_DNS", "SEAU", "CODE_INVITATION", "EXEMPLE"];
for (const [i, nom] of [[0, "survie-gifi"], [1, "cloudex-mcp"], [2, "cloudex-site"]]) {
  const p = plan.workers[i], w = workers.find((x) => x.nom === nom), declarees = new Set([...p.liaisons.map((l) => l.name), ...p.secrets]);
  verifie("installation guidée, " + p.nom + " : un nom qui n'est à aucune installation faite avec les scripts", !workers.some((x) => x.nom === p.nom));
  const lus = new Set();
  for (const f of w.sources) for (const m of lire(f).matchAll(/\benv\.([A-Z][A-Z0-9_]*)\b/g)) lus.add(m[1]);
  const manque = [...lus].filter((n) => !declarees.has(n) && !w.essais.includes(n) && !w.guidee?.includes(n) && !(absentes.includes(n) && !(n === "SEAU" && i < 2)));
  verifie("installation guidée, " + p.nom + " : tout ce que le Worker lit est déclaré" + (manque.length ? " (manque " + manque.join(", ") + ")" : ""), !manque.length);
  // Un import oublié : l'installation échouerait chez Cloudflare, pas ici.
  const importes = Object.keys(p.modules).filter((m) => m.endsWith(".js")).flatMap((m) => [...lire(p.dossier + "/" + m).matchAll(/^import\b[^"']*["']\.\/([^"']+)["']/gm)].map((x) => x[1]));
  // Un module renommé ou retiré : l'appli, qui les embarque, ne se compilerait plus.
  const oublies = importes.filter((m) => !p.modules[m]).concat(Object.keys(p.modules).filter((m) => !existsSync(depot + "/" + p.dossier + "/" + m)));
  verifie("installation guidée, " + p.nom + " : modules importés tous envoyés, et tous là" + (oublies.length ? " (manque " + oublies.join(", ") + ")" : ""), importes.length > 0 && !oublies.length);
  for (const l of p.liaisons.filter((l) => l.namespace_id)) { verifie("limiteur " + p.nom + "/" + l.name + " : namespace à lui seul", !ids.has(l.namespace_id)); ids.set(l.namespace_id, p.nom); }
}
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
