// Vérifie la syntaxe des <script> écrits dans les pages (app/ui/index.html, site/*.html) : chaque
// bloc est copié dans un fichier temporaire puis passé à « node --check ».
// Usage : node scripts-des-pages.mjs <page.html> [<page.html>…]
import { readFileSync, writeFileSync, mkdtempSync, rmSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { tmpdir } from "node:os";
import { join, basename } from "node:path";

const dossier = mkdtempSync(join(tmpdir(), "cloudex-scripts-"));
let fautes = 0, blocs = 0;
for (const page of process.argv.slice(2)) {
  const html = readFileSync(page, "utf8");
  let n = 0;
  for (const m of html.matchAll(/<script\b([^>]*)>([\s\S]*?)<\/script>/g)) {
    // Ni les scripts chargés d'ailleurs, ni les données (JSON) rangées dans la page.
    if (/\bsrc=/.test(m[1]) || /type="application\/(ld\+)?json"/.test(m[1])) continue;
    n++; blocs++;
    const fichier = join(dossier, basename(page) + "." + n + (/type="module"/.test(m[1]) ? ".mjs" : ".cjs"));
    // Les lignes d'avant sont gardées vides : l'erreur donne la vraie ligne de la page.
    writeFileSync(fichier, "\n".repeat(html.slice(0, m.index).split("\n").length - 1) + m[2]);
    const r = spawnSync(process.execPath, ["--check", fichier], { encoding: "utf8" });
    if (r.status !== 0) { fautes++; console.log("ECHEC " + page + " (script " + n + ")\n" + r.stderr); }
  }
  console.log("OK   " + page + " : " + n + " script(s)");
}
rmSync(dossier, { recursive: true, force: true });
console.log(blocs + " script(s) vérifié(s), " + fautes + " en échec");
process.exit(fautes ? 1 : 0);
