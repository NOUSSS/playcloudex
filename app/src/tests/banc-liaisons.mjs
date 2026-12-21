// Banc des liaisons : tout ce qu'un Worker lit dans son environnement (env.NOM) doit être connu de
// son script de mise en ligne. Une liaison oubliée ne fait pas d'erreur à l'envoi : Cloudflare la
// retire et le Worker s'en passe en silence. Les scripts PowerShell sont lus, jamais lancés.
// Usage : node banc-liaisons.mjs <dépôt>
import { readFileSync } from "node:fs";
const depot = process.argv[2];
const lire = (f) => readFileSync(depot + "/" + f, "utf8");
const workers = [
  // « essais » : noms que seuls les bancs donnent (faux Cloudflare, faux playit), jamais en ligne.
  { nom: "survie-gifi", sources: ["app/src/worker/survie-gifi.js", "app/src/worker/palworld.js"], script: "app/src/worker/deployer.ps1", essais: ["API_CF", "API_DOH", "API_PLAYIT"] },
  { nom: "cloudex-site", sources: ["site/worker.js"], script: "site/deployer.ps1", essais: [] },
  { nom: "cloudex-mcp", sources: ["app/src/worker/mcp.js", "app/src/worker/mcp-outils.js", "app/src/worker/mcp-monde.js"], script: "app/src/worker/deployer-mcp.ps1", essais: [] },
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
    if (w.essais.includes(n)) continue;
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
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
