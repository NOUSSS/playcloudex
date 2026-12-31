// Garde-fou des consignes des agents (AGENTS.md, CLAUDE.md, .claude/rules, DESIGN.md, PRODUCT.md) : taille bornée, et
// chaque chemin du dépôt cité entre accents graves (`app/src/…`, `site/…`, `docs/…`, `.claude/rules/…`) existe
// encore. Les fichiers hors dépôt (secrets, ignorés par git) ne sont pas vérifiés. À côté de chaque
// AGENTS.md, un CLAUDE.md qui ne contient que « @AGENTS.md » : sans lui, Claude Code ne le lit pas.
// Une partie retirée parle de quelque chose qui n'existe plus, sinon la règle est perdue.
// Usage : node verif-consignes.mjs <racine du dépôt> [commit de départ, sinon là où la branche quitte origin/main]
import { readFileSync, existsSync, readdirSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { execFileSync } from "node:child_process";

const racine = process.argv[2];
const MAX_RACINE = 7000, MAX_DOSSIER = 6200;   // caractères, au plus près : une règle de plus en remplace une autre
const fichiers = [];
const parcourir = (d, dansClaude) => {
  for (const n of readdirSync(d)) {
    if (n === ".git" || n === "node_modules") continue;
    const p = join(d, n);
    if (statSync(p).isDirectory()) parcourir(p, dansClaude || n === ".claude");
    else if (n === "AGENTS.md" || n === "CLAUDE.md" || n === "DESIGN.md" || n === "PRODUCT.md" || (dansClaude && n.endsWith(".md"))) fichiers.push(p);
  }
};
parcourir(racine, false);

const ignore = (c) => {
  try { execFileSync("git", ["-C", racine, "check-ignore", "-q", c]); return true; } catch { return false; }
};
let fautes = 0;
for (const f of fichiers) {
  const rel = relative(racine, f), texte = readFileSync(f, "utf8");
  const max = rel === "AGENTS.md" || rel === "CLAUDE.md" ? MAX_RACINE : MAX_DOSSIER;
  if (rel.endsWith("AGENTS.md")) {
    const voisin = f.replace(/AGENTS\.md$/, "CLAUDE.md");
    if (!existsSync(voisin) || readFileSync(voisin, "utf8").trim() !== "@AGENTS.md") {
      console.error(`${rel} : il lui faut un CLAUDE.md voisin, avec « @AGENTS.md » pour seul contenu`); fautes++;
    }
  }
  if (texte.length > max) { console.error(`${rel} : ${texte.length} caractères, ${max} au plus : raccourcis, ou range dans le dossier concerné. Ne retire qu'une règle fausse, ou qu'un contrôle vérifie déjà`); fautes++; }
  for (const [, c] of texte.matchAll(/`((?:app\/src|app\/ui|site|docs|\.claude\/rules)\/[^`\s]*)`/g)) {
    if (/[<>*]/.test(c) || existsSync(join(racine, c)) || ignore(c)) continue;
    console.error(`${rel} : chemin introuvable ${c}`); fautes++;
  }
}
const git = (...a) => { try { return execFileSync("git", ["-C", racine, ...a], { maxBuffer: 1 << 28, stdio: ["ignore", "pipe", "ignore"] }).toString(); } catch { return ""; } };
const depart = process.argv[3] || git("merge-base", "HEAD", "origin/main").trim();
if (depart) {
  const tout = fichiers.map((f) => readFileSync(f, "utf8")).join("\n");
  for (const f of git("ls-tree", "-r", "--name-only", depart).split("\n").filter((n) => /(^|\/)AGENTS\.md$|^\.claude\/rules\/.*\.md$/.test(n)))
    for (const [titre] of git("show", depart + ":" + f).matchAll(/^#+ .*`.*$/gm)) for (const [, nom] of titre.matchAll(/`([^`]+)`/g))
      if (!tout.includes(nom) && git("grep", "-lF", nom, "--", ":!*.md")) { console.error(`${f} : « ${titre} » retiré alors que ${nom} existe toujours : remets ses règles, plus courtes`); fautes++; }
} else console.log("Parties retirées non vérifiées : origin/main introuvable");
if (fautes) process.exit(1);
console.log(`${fichiers.length} fichiers de consignes vérifiés`);
